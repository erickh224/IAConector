namespace Maxxa.Shared.Abstractions.Knowledge;

public sealed class LocalDocumentFile {
    public required string RelativePath { get; init; }
    public required string FileName { get; init; }
    public required byte[] Content { get; init; }
    public required long SizeBytes { get; init; }
    public string? MimeType { get; init; }
}
