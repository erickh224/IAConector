namespace Maxxa.Shared.Abstractions.Knowledge;

public sealed class LocalDocumentSearchHit {
    public required string RelativePath { get; init; }
    public required string MatchKind { get; init; }
    public string? Snippet { get; init; }
}
