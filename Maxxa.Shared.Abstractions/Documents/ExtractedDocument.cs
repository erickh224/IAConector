namespace Maxxa.Shared.Abstractions.Documents;

public sealed class ExtractedDocument {
    public string? Text { get; init; }
    public bool HasExtractableText { get; init; }
    public byte[]? RawContent { get; init; }
    public string MimeType { get; init; } = null!;
    public string? FileName { get; init; }
}
