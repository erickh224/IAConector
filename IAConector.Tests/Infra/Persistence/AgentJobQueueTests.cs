using System.Collections.Concurrent;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.Repositories;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Tests.Infra.Persistence;

public class AgentJobQueueTests : IDisposable {

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(15);
    private static readonly DateTime _t0 = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Empty_queue_claims_nothing() {
        (await Queue().ClaimNextAsync("PC:1:1", _lease)).Should().BeNull();
    }

    [Fact]
    public async Task Oldest_job_is_claimed_first_and_leased_to_the_worker() {
        var newer = await EnqueueAsync("chat-a", "nuevo", _t0.AddSeconds(5));
        var older = await EnqueueAsync("chat-b", "viejo", _t0);

        var claimed = await Queue().ClaimNextAsync("PC:1:1", _lease);

        claimed!.Id.Should().Be(older);
        claimed.Message.Text.Should().Be("viejo");
        claimed.Attempts.Should().Be(1);
        var row = await JobAsync(older);
        row.Status.Should().Be(AgentJobStatus.Running);
        row.LockedBy.Should().Be("PC:1:1");
        row.LockedUntil.Should().BeCloseTo(DateTime.UtcNow + _lease, TimeSpan.FromMinutes(1));
        row.StartedAt.Should().NotBeNull();
        (await JobAsync(newer)).Status.Should().Be(AgentJobStatus.Queued);
    }

    [Fact]
    public async Task Conversation_with_a_running_job_waits_while_other_conversations_advance() {
        var first = await EnqueueAsync("chat-a", "uno", _t0);
        var second = await EnqueueAsync("chat-a", "dos", _t0.AddSeconds(1));
        var other = await EnqueueAsync("chat-b", "otro", _t0.AddSeconds(2));

        var claims = new[] {
            await Queue().ClaimNextAsync("PC:1:1", _lease),
            await Queue().ClaimNextAsync("PC:1:2", _lease),
            await Queue().ClaimNextAsync("PC:1:3", _lease)
        };

        claims.Select(x => x?.Id).Should().Equal(first, other, null);
        await Queue().CompleteAsync(first, "PC:1:1");
        (await Queue().ClaimNextAsync("PC:1:3", _lease))!.Id.Should().Be(second);
    }

    [Fact]
    public async Task Lease_is_renewed_and_completed_only_by_its_owner() {
        var id = await EnqueueAsync("chat-a", "hola", _t0);
        await Queue().ClaimNextAsync("PC:1:1", _lease);

        (await Queue().RenewLeaseAsync(id, "PC:1:2", _lease)).Should().BeFalse();
        (await Queue().CompleteAsync(id, "PC:1:2")).Should().BeFalse();
        (await Queue().RenewLeaseAsync(id, "PC:1:1", TimeSpan.FromHours(2))).Should().BeTrue();
        (await JobAsync(id)).LockedUntil.Should().BeCloseTo(DateTime.UtcNow.AddHours(2), TimeSpan.FromMinutes(1));
        (await Queue().CompleteAsync(id, "PC:1:1")).Should().BeTrue();

        var row = await JobAsync(id);
        row.Status.Should().Be(AgentJobStatus.Completed);
        row.LockedBy.Should().BeNull();
        row.LockedUntil.Should().BeNull();
        row.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Failed_attempt_goes_back_to_the_queue_until_attempts_run_out() {
        var id = await EnqueueAsync("chat-a", "hola", _t0, maxAttempts: 2);

        await Queue().ClaimNextAsync("PC:1:1", _lease);
        (await Queue().FailAsync(id, "PC:1:1", "primer error")).Should().BeTrue();
        var requeued = await JobAsync(id);
        requeued.Status.Should().Be(AgentJobStatus.Queued);
        requeued.Error.Should().Be("primer error");
        requeued.CompletedAt.Should().BeNull();

        await Queue().ClaimNextAsync("PC:1:1", _lease);
        await Queue().FailAsync(id, "PC:1:1", "segundo error");
        var failed = await JobAsync(id);
        failed.Status.Should().Be(AgentJobStatus.Failed);
        failed.Attempts.Should().Be(2);
        failed.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Unreadable_payload_is_failed_instead_of_handed_to_a_worker() {
        var id = await EnqueueAsync("chat-a", "hola", _t0);
        await using(var context = _database.CreateContext()) {
            await context.AgentJobs.Where(x => x.Id == id).ExecuteUpdateAsync(set => set.SetProperty(x => x.PayloadJson, "{"));
        }

        (await Queue().ClaimNextAsync("PC:1:1", _lease)).Should().BeNull();

        var row = await JobAsync(id);
        row.Status.Should().Be(AgentJobStatus.Queued);
        row.Error.Should().StartWith("Payload ilegible");
    }

    [Fact]
    public async Task Expired_leases_of_other_processes_are_requeued_or_failed() {
        var retry = await EnqueueAsync("chat-a", "reintenta", _t0);
        var exhausted = await EnqueueAsync("chat-b", "agotado", _t0.AddSeconds(1), maxAttempts: 1);
        var mine = await EnqueueAsync("chat-c", "mio", _t0.AddSeconds(2));
        await Queue().ClaimNextAsync("PC:1:1", _lease);
        await Queue().ClaimNextAsync("PC:1:2", _lease);
        await Queue().ClaimNextAsync("PC:2:1", _lease);
        await ExpireLeasesAsync();

        var touched = await Queue().ReapExpiredLeasesAsync("PC:2:");

        touched.Should().Be(2);
        (await JobAsync(retry)).Status.Should().Be(AgentJobStatus.Queued);
        var failed = await JobAsync(exhausted);
        failed.Status.Should().Be(AgentJobStatus.Failed);
        failed.Error.Should().Contain("lease vencido");
        (await JobAsync(mine)).Status.Should().Be(AgentJobStatus.Running);
    }

    [Fact]
    public async Task Orphans_of_a_previous_process_on_this_machine_are_recovered_at_startup() {
        var orphan = await EnqueueAsync("chat-a", "huerfano", _t0);
        var current = await EnqueueAsync("chat-b", "actual", _t0.AddSeconds(1));
        var otherMachine = await EnqueueAsync("chat-c", "otra", _t0.AddSeconds(2));
        await Queue().ClaimNextAsync("PC:1:1", _lease);
        await Queue().ClaimNextAsync("PC:2:1", _lease);
        await Queue().ClaimNextAsync("OTRA:1:1", _lease);

        var recovered = await Queue().RecoverOrphansAsync("PC:", "PC:2:");

        recovered.Should().Be(1);
        (await JobAsync(orphan)).Status.Should().Be(AgentJobStatus.Queued);
        (await JobAsync(current)).Status.Should().Be(AgentJobStatus.Running);
        (await JobAsync(otherMachine)).Status.Should().Be(AgentJobStatus.Running);
    }

    [Fact]
    public async Task Workers_competing_on_the_same_file_never_claim_the_same_job() {
        using var file = new SqliteTestFile();
        await using(var context = file.CreateContext()) {
            await context.ApplyMigrationsAsync();
            var queue = new AgentJobQueue(context);
            for(var i = 0; i < 40; i++) {
                await queue.EnqueueAsync(Message($"chat-{i}", "hola"));
            }
        }

        var claimed = new ConcurrentBag<Guid>();
        await Task.WhenAll(Enumerable.Range(1, 6).Select(worker => Task.Run(async () => {
            await using var context = file.CreateContext();
            var queue = new AgentJobQueue(context);
            while(await queue.ClaimNextAsync($"PC:1:{worker}", _lease) is { } job) {
                claimed.Add(job.Id);
                context.ChangeTracker.Clear();
            }
        })));

        claimed.Should().HaveCount(40).And.OnlyHaveUniqueItems();
    }

    private AgentJobQueue Queue() => new(_database.CreateContext());

    private async Task<Guid> EnqueueAsync(string conversationId, string text, DateTime createdAt, int maxAttempts = 3) {
        await using var context = _database.CreateContext();
        var id = await new AgentJobQueue(context).EnqueueAsync(Message(conversationId, text), maxAttempts);
        await context.AgentJobs.Where(x => x.Id == id).ExecuteUpdateAsync(set => set.SetProperty(x => x.CreatedAt, createdAt));
        return id;
    }

    private async Task ExpireLeasesAsync() {
        await using var context = _database.CreateContext();
        await context.AgentJobs.Where(x => x.Status == AgentJobStatus.Running).ExecuteUpdateAsync(set => set.SetProperty(x => x.LockedUntil, DateTime.UtcNow.AddMinutes(-1)));
    }

    private async Task<AgentJob> JobAsync(Guid id) {
        await using var context = _database.CreateContext();
        return await context.AgentJobs.AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private static InboundChatMessage Message(string conversationId, string text) => new() {
        MessageId = Guid.NewGuid().ToString("N"),
        Channel = ChatChannel.Telegram,
        ConversationId = conversationId,
        Sender = new ChatUser { Id = "1" },
        Text = text,
        ReceivedAtUtc = _t0
    };
}
