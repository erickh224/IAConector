using AwesomeAssertions;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.Repositories;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Tests.Infra.Persistence;

public class DataRetentionStoreTests : IDisposable {

    private static readonly DateTime _cutoff = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _old = _cutoff.AddDays(-3);
    private static readonly DateTime _recent = _cutoff.AddHours(1);
    private static readonly DateTime _pendingCutoff = _cutoff.AddDays(-30);

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Only_finished_jobs_are_deleted() {
        await SeedAsync(context => context.AgentJobs.AddRange(
            Job(AgentJobStatus.Completed, _old),
            Job(AgentJobStatus.Failed, _old),
            Job(AgentJobStatus.Completed, _recent),
            Job(AgentJobStatus.Queued, null),
            Job(AgentJobStatus.Running, null)));

        var result = await PurgeAsync();

        result.AgentJobs.Should().Be(2);
        await using var context = _database.CreateContext();
        (await context.AgentJobs.Select(x => x.Status).ToListAsync()).Should().BeEquivalentTo([AgentJobStatus.Completed, AgentJobStatus.Queued, AgentJobStatus.Running]);
    }

    [Fact]
    public async Task What_the_bot_needs_to_run_is_never_deleted() {
        var principal = new ChatPrincipal { Id = Guid.NewGuid(), Role = ChatRoles.Owner, CreatedAt = _old };
        await SeedAsync(context => {
            context.ChatPrincipals.Add(principal);
            context.ChatIdentities.Add(new ChatIdentity { Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = "1", PrincipalId = principal.Id, CreatedAt = _old, LastSeenAt = _old });
            context.ChatConversations.Add(new ChatConversation { Id = Guid.NewGuid(), Channel = "Telegram", ExternalConversationId = "-100", CreatedAt = _old, LastSeenAt = _old });
            context.SessionTopics.Add(new SessionTopic { Id = Guid.NewGuid(), Channel = "Telegram", ChatId = "-100", PaneId = "p1", TerminalId = "t1", ThreadId = 7, Name = "api", CreatedAt = _old, UpdatedAt = _old });
            context.HerdrTranscriptMarks.Add(new HerdrTranscriptMarkRecord { TerminalId = "t1", TranscriptFile = "a.jsonl", Mark = 10, UpdatedAt = _old });
            context.HerdrDelegations.AddRange(Delegation("enCurso", endedAt: null), Delegation("terminada", endedAt: _old));
        });

        var result = await PurgeAsync();

        result.HerdrDelegations.Should().Be(1);
        await using var context = _database.CreateContext();
        (await context.ChatPrincipals.CountAsync()).Should().Be(1);
        (await context.ChatIdentities.CountAsync()).Should().Be(1);
        (await context.ChatConversations.CountAsync()).Should().Be(1);
        (await context.SessionTopics.CountAsync()).Should().Be(1);
        (await context.HerdrTranscriptMarks.CountAsync()).Should().Be(1);
        (await context.HerdrDelegations.SingleAsync()).Id.Should().Be("enCurso");
    }

    [Fact]
    public async Task Access_requests_nobody_answered_in_a_month_are_deleted() {
        var principal = new ChatPrincipal { Id = Guid.NewGuid(), Role = ChatRoles.Reader, CreatedAt = _old };
        await SeedAsync(context => {
            context.ChatPrincipals.Add(principal);
            context.ChatIdentities.AddRange(
                Identity("viejo", ChatIdentityStatus.Pending, _pendingCutoff.AddDays(-1)),
                Identity("nuevo", ChatIdentityStatus.Pending, _pendingCutoff.AddDays(1)),
                Identity("bloqueado", ChatIdentityStatus.Blocked, _pendingCutoff.AddDays(-5)),
                Identity("aprobado", ChatIdentityStatus.Active, _pendingCutoff.AddDays(-5), principal.Id));
        });

        var result = await PurgeAsync();

        result.PendingIdentities.Should().Be(1);
        await using var context = _database.CreateContext();
        (await context.ChatIdentities.Select(x => x.ExternalUserId).ToListAsync()).Should().BeEquivalentTo(["nuevo", "bloqueado", "aprobado"]);
    }

    private static ChatIdentity Identity(string externalUserId, string status, DateTime createdAt, Guid? principalId = null) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = externalUserId, Status = status, PrincipalId = principalId, CreatedAt = createdAt
    };

    private async Task SeedAsync(Action<IAConectorDbContext> seed) {
        await using var context = _database.CreateContext();
        seed(context);
        await context.SaveChangesAsync();
    }

    private async Task<IAConector.Abstractions.Persistence.DataRetentionResult> PurgeAsync() {
        await using var context = _database.CreateContext();
        return await new DataRetentionStore(context).PurgeOlderThanAsync(_cutoff, _pendingCutoff);
    }

    private static AgentJob Job(string status, DateTime? completedAt) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = Guid.NewGuid().ToString("N"), SenderId = "1", PayloadJson = "{}", Status = status, CreatedAt = _old, CompletedAt = completedAt
    };

    private static HerdrDelegationRecord Delegation(string id, DateTime? endedAt) => new() {
        Id = id, PaneId = "p1", SessionName = "api", Instruction = "revisa", Channel = "Telegram", ConversationId = "-100", UserId = "1", State = "Sent", CreatedAt = _old, EndedAt = endedAt
    };
}
