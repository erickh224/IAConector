namespace IAConector.Abstractions.Persistence;

public sealed record StoredTranscriptMark {
    public const int MaxTerminalIdChars = 60;
    public const int MaxTranscriptFileChars = 1024;

    public required string TerminalId { get; init; }
    public required string TranscriptFile { get; init; }
    public long Mark { get; init; }
    public long? ClaimFrom { get; init; }
    public long? ClaimTo { get; init; }
    public DateTimeOffset? ClaimedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

public interface IHerdrTranscriptMarkStore {
    Task<IReadOnlyList<StoredTranscriptMark>> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(StoredTranscriptMark mark, CancellationToken cancellationToken = default);

    Task PurgeAsync(DateTimeOffset updatedBefore, CancellationToken cancellationToken = default);
}
