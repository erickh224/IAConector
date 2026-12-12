namespace IAConector.Infra.Documents.Options;

public sealed class PdfOptions {
    public const string SectionName = "Pdf";

    public string BrowserPath { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 45;

    public int MaxMarkdownChars { get; set; } = 200_000;

    public long MaxPdfBytes { get; set; } = 20L * 1024 * 1024;
}
