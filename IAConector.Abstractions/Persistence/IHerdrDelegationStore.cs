using IAConector.Abstractions.Chat;

namespace IAConector.Abstractions.Persistence;

public sealed record StoredHerdrDelegation {
    public const int MaxSessionNameChars = 128;

    public required string Id { get; init; }
    public string TerminalId { get; init; } = string.Empty;
    public required string PaneId { get; init; }
    public required string SessionName { get; init; }
    public int Number { get; init; }
    public required string Instruction { get; init; }
    public required ChatChannel Channel { get; init; }
    public required string ConversationId { get; init; }
    public required string UserId { get; init; }

    public string? ReplyToMessageId { get; init; }
    public required string State { get; init; }
    public bool Direct { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public DateTimeOffset? ResumedAt { get; init; }
    public long SentSeq { get; init; }
    public bool SawActivity { get; init; }
    public string? TranscriptFile { get; init; }
    public long TranscriptMark { get; init; }
    public int PromptVersion { get; init; }
    public string PermissionSignature { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string> PermissionChoices { get; init; } = new Dictionary<string, string>();

    public string? PendingNotice { get; init; }
    public int DeliveryAttempts { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
}

public interface IHerdrDelegationStore {
    Task<IReadOnlyList<StoredHerdrDelegation>> LoadAsync(DateTimeOffset endedSince, CancellationToken cancellationToken = default);

    Task SaveAsync(StoredHerdrDelegation delegation, CancellationToken cancellationToken = default);

    Task PurgeEndedAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken = default);
}
