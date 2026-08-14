namespace Maxxa.Shared.Abstractions.Knowledge;

public sealed class LocalDocumentInfo {
    public required string RelativePath { get; init; }
    public required bool IsDirectory { get; init; }
    public long? SizeBytes { get; init; }
}
