using Maxxa.Shared.Abstractions.Documents;

namespace Maxxa.Infra.Documents;

public sealed class DocumentTextExtractor : IDocumentTextExtractor {

    public Task<ExtractedDocument> ExtractAsync(byte[] content, string mimeType, string? fileName = null, CancellationToken cancellationToken = default) {
        cancellationToken.ThrowIfCancellationRequested();

        if(mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) {
            var text = System.Text.Encoding.UTF8.GetString(content);
            return Task.FromResult(new ExtractedDocument {
                Text = text,
                HasExtractableText = !string.IsNullOrWhiteSpace(text),
                RawContent = content,
                MimeType = mimeType,
                FileName = fileName
            });
        }

        return Task.FromResult(new ExtractedDocument {
            HasExtractableText = false,
            RawContent = content,
            MimeType = mimeType,
            FileName = fileName
        });
    }
}
