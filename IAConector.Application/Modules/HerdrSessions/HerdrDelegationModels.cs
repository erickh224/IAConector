using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrRequester(ChatChannel Channel, string ConversationId, string UserId);

public sealed record HerdrDelegationTicket(string Id, HerdrSession Session, bool Queued, int QueuePosition);

public sealed record HerdrDelegationSnapshot(string Id, int Number, string SessionName, string PaneId, string State, string Instruction, TimeSpan Age);

public sealed record HerdrButtonOutcome(string Ack, string? ReplacementText);

public sealed record HerdrCreatedSession(string PaneId, string Label, string Cwd, string? QueuedDelegationId);

internal enum HerdrDelegationState {
    Queued,
    Sent,
    Blocked
}

internal sealed class HerdrDelegation {
    public required string Id { get; init; }
    public required string PaneId { get; init; }
    public required string SessionName { get; init; }
    public required string Instruction { get; init; }
    public required HerdrRequester Requester { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public int Number { get; set; }
    public HerdrDelegationState State { get; set; } = HerdrDelegationState.Queued;
    public DateTimeOffset? SentAt { get; set; }
    public long SentSeq { get; set; }
    public bool SawActivity { get; set; }
    public DateTimeOffset? ResumedAt { get; set; }
    public Dictionary<string, string> PermissionChoices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class HerdrDelegationButtons {
    public const string Prefix = "hd:";
}
