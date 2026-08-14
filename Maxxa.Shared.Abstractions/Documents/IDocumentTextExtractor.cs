namespace Maxxa.Shared.Abstractions.Documents;

public interface IDocumentTextExtractor {
    Task<ExtractedDocument> ExtractAsync(byte[] content, string mimeType, string? fileName = null, CancellationToken cancellationToken = default);
}
