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
    public async Task Old_history_and_audit_are_deleted_and_recent_ones_kept() {
        await SeedAsync(context => {
            context.ChatInteractions.AddRange(Interaction(_old), Interaction(_recent));
            context.ToolExecutionAudits.AddRange(Audit(_old), Audit(_recent));
        });

        var result = await PurgeAsync();

        result.ChatInteractions.Should().Be(1);
        result.ToolExecutionAudits.Should().Be(1);
        await using var context = _database.CreateContext();
        (await context.ChatInteractions.SingleAsync()).CreatedAt.Should().Be(_recent);
        (await context.ToolExecutionAudits.SingleAsync()).CreatedAt.Should().Be(_recent);
    }

    [Fact]
    public async Task Finished_sessions_go_with_their_messages_and_active_sessions_stay_whole() {
        var closedLongAgo = Session(AgentSessionStatus.Closed, closedAt: _old);
        var closedRecently = Session(AgentSessionStatus.Closed, closedAt: _recent);
        var activeButIdle = Session(AgentSessionStatus.Active, closedAt: null);
        await SeedAsync(context => {
            context.AgentSessions.AddRange(closedLongAgo, closedRecently, activeButIdle);
            context.AgentMessages.AddRange(Message(closedLongAgo, 1), Message(closedLongAgo, 2), Message(closedRecently, 1), Message(activeButIdle, 1));
        });

        var result = await PurgeAsync();

        result.AgentSessions.Should().Be(1);
        result.AgentMessages.Should().Be(2);
        await using var context = _database.CreateContext();
        (await context.AgentSessions.Select(x => x.Id).ToListAsync()).Should().BeEquivalentTo([closedRecently.Id, activeButIdle.Id]);
        (await context.AgentMessages.Select(x => x.SessionId).ToListAsync()).Should().BeEquivalentTo([closedRecently.Id, activeButIdle.Id]);
    }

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
            context.AgentModeStates.Add(new AgentModeState { Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = "-100", Enabled = true, CreatedAt = _old, LastActivityAt = _old });
            context.McpServerConfigs.Add(new McpServerConfig { Id = Guid.NewGuid(), Name = "linear", Url = "https://mcp.linear.app/mcp", CreatedAt = _old });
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
        (await context.AgentModeStates.CountAsync()).Should().Be(1);
        (await context.McpServerConfigs.CountAsync()).Should().Be(1);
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

    private static ChatInteraction Interaction(DateTime createdAt) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = "chat", SenderId = "1", Status = "ok", CreatedAt = createdAt
    };

    private static ToolExecutionAudit Audit(DateTime createdAt) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = "chat", SenderId = "1", ToolName = "herdr_list_sessions", PolicyDecision = "allow", Outcome = "ok", CreatedAt = createdAt
    };


    // Las sesiones activas quedan con actividad vieja a propósito: solo se borran las cerradas.
    private static AgentSession Session(string status, DateTime? closedAt) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = "chat", Status = status, CreatedAt = _old.AddDays(-1), LastActivityAt = _old, ClosedAt = closedAt
    };

    private static AgentMessage Message(AgentSession session, int sequence) => new() {
        Id = Guid.NewGuid(), SessionId = session.Id, Sequence = sequence, Role = "user", Text = "hola", CreatedAt = _old
    };

    private static AgentJob Job(string status, DateTime? completedAt) => new() {
        Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = Guid.NewGuid().ToString("N"), SenderId = "1", PayloadJson = "{}", Status = status, CreatedAt = _old, CompletedAt = completedAt
    };

    private static HerdrDelegationRecord Delegation(string id, DateTime? endedAt) => new() {
        Id = id, PaneId = "p1", SessionName = "api", Instruction = "revisa", Channel = "Telegram", ConversationId = "-100", UserId = "1", State = "Sent", CreatedAt = _old, EndedAt = endedAt
    };
}
