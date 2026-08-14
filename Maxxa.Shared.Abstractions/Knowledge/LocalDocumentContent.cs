namespace Maxxa.Shared.Abstractions.Knowledge;

public sealed class LocalDocumentContent {
    public required string RelativePath { get; init; }
    public required string Text { get; init; }
    public required bool Truncated { get; init; }
    public long SizeBytes { get; init; }
}
