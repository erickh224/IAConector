using IAConector.Abstractions.Documents;
using IAConector.Abstractions.Speech;
using Microsoft.Extensions.Logging;

namespace IAConector.Infra.Documents;

public sealed class DocumentTextExtractor : IDocumentTextExtractor {

    private readonly ISpeechToTextEngine _speechToTextEngine;
    private readonly ILogger<DocumentTextExtractor> _logger;

    public DocumentTextExtractor(ISpeechToTextEngine speechToTextEngine, ILogger<DocumentTextExtractor> logger) {
        _speechToTextEngine = speechToTextEngine;
        _logger = logger;
    }

    public async Task<ExtractedDocument> ExtractAsync(byte[] content, string mimeType, string? fileName = null, CancellationToken cancellationToken = default) {
        cancellationToken.ThrowIfCancellationRequested();

        if(mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) {
            var text = System.Text.Encoding.UTF8.GetString(content);
            return new ExtractedDocument {
                Text = text,
                HasExtractableText = !string.IsNullOrWhiteSpace(text),
                RawContent = content,
                MimeType = mimeType,
                FileName = fileName
            };
        }

        if(mimeType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) && _speechToTextEngine.IsEnabled) {
            try {
                var transcript = await _speechToTextEngine.TranscribeAsync(content, mimeType, fileName, cancellationToken);
                if(!string.IsNullOrWhiteSpace(transcript)) {
                    return new ExtractedDocument {
                        Text = transcript,
                        HasExtractableText = true,
                        RawContent = content,
                        MimeType = mimeType,
                        FileName = fileName
                    };
                }
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                // No hacemos que falle todo el mensaje por un error de transcripción: se degrada
                // al mensaje genérico de "no se pudo extraer texto" más abajo.
                _logger.LogError(ex, "Falló la transcripción de audio para '{FileName}' ({MimeType})", fileName, mimeType);
            }
        }

        return new ExtractedDocument {
            HasExtractableText = false,
            RawContent = content,
            MimeType = mimeType,
            FileName = fileName
        };
    }
}
