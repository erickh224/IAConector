namespace IAConector.Abstractions.Documents;

public sealed record MarkdownPdfRequest(string Markdown, string Title, string Subtitle);

public sealed class PdfRenderingException(string message, Exception? innerException = null) : Exception(message, innerException);

public interface IMarkdownPdfRenderer {
    bool IsAvailable { get; }

    Task<byte[]> RenderAsync(MarkdownPdfRequest request, CancellationToken cancellationToken = default);
}
