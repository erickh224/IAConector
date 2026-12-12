using System.Diagnostics;
using System.Text;
using IAConector.Abstractions.Documents;
using IAConector.Infra.Documents.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Documents.Pdf;

public sealed class HeadlessBrowserPdfRenderer : IMarkdownPdfRenderer {

    public const string TruncatedNote = "\n\n*(respuesta recortada para el PDF)*";

    private const int _cleanupAttempts = 5;
    private static readonly TimeSpan _cleanupPause = TimeSpan.FromMilliseconds(300);

    private readonly IOptionsMonitor<PdfOptions> _options;
    private readonly ILogger<HeadlessBrowserPdfRenderer> _logger;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public HeadlessBrowserPdfRenderer(IOptionsMonitor<PdfOptions> options, ILogger<HeadlessBrowserPdfRenderer> logger) {
        _options = options;
        _logger = logger;
    }

    public bool IsAvailable => PdfBrowserLocator.Find(_options.CurrentValue.BrowserPath) != null;

    public async Task<byte[]> RenderAsync(MarkdownPdfRequest request, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var browser = PdfBrowserLocator.Find(options.BrowserPath)
            ?? throw new PdfRenderingException(string.IsNullOrWhiteSpace(options.BrowserPath)
                ? "no encontré Microsoft Edge ni Google Chrome en este equipo."
                : "no encontré el navegador de Pdf:BrowserPath (tiene que ser una ruta completa a Edge o Chrome).");
        var html = BuildHtml(request, Math.Max(1000, options.MaxMarkdownChars));
        var timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 5, 300));
        var maxBytes = Math.Max(1024 * 1024, options.MaxPdfBytes);

        await _oneAtATime.WaitAsync(cancellationToken);
        string? workDir = null;
        try {
            workDir = CreateWorkDirectory();
            var htmlPath = Path.Combine(workDir, "page.html");
            var pdfPath = Path.Combine(workDir, "page.pdf");
            await File.WriteAllTextAsync(htmlPath, html, new UTF8Encoding(false), cancellationToken);
            await RunBrowserAsync(browser, BrowserArguments(workDir, htmlPath, pdfPath), workDir, timeout, cancellationToken);
            return await ReadPdfAsync(pdfPath, maxBytes, cancellationToken);
        } finally {
            if(workDir != null) {
                await DeleteAsync(workDir);
            }

            _oneAtATime.Release();
        }
    }

    private static string CreateWorkDirectory() {
        try {
            return Directory.CreateTempSubdirectory("iaconector-pdf-").FullName;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            throw new PdfRenderingException("no pude crear la carpeta temporal para armarlo.", ex);
        }
    }

    public static IReadOnlyList<string> BrowserArguments(string workDir, string htmlPath, string pdfPath) {
        return [
            "--headless=new",
            "--disable-gpu",
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-extensions",
            "--disable-component-extensions-with-background-pages",
            "--disable-background-networking",
            "--disable-component-update",
            "--disable-default-apps",
            "--disable-sync",
            "--disable-features=Translate,MediaRouter,OptimizationHints",
            "--mute-audio",
            "--no-pdf-header-footer",
            "--print-to-pdf-no-header",
            $"--user-data-dir={Path.Combine(workDir, "profile")}",
            $"--print-to-pdf={pdfPath}",
            new Uri(htmlPath).AbsoluteUri
        ];
    }

    private static string BuildHtml(MarkdownPdfRequest request, int maxMarkdownChars) {
        var markdown = request.Markdown.Length > maxMarkdownChars ? request.Markdown[..maxMarkdownChars] + TruncatedNote : request.Markdown;
        try {
            return MarkdownHtml.BuildDocument(markdown, request.Title, request.Subtitle);
        } catch(System.Text.RegularExpressions.RegexMatchTimeoutException ex) {
            throw new PdfRenderingException("la respuesta tiene un formato que no pude leer a tiempo.", ex);
        }
    }

    private async Task RunBrowserAsync(string browser, IReadOnlyList<string> arguments, string workDir, TimeSpan timeout, CancellationToken cancellationToken) {
        var start = new ProcessStartInfo(browser) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workDir
        };
        foreach(var argument in arguments) {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try {
            process.Start();
        } catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException) {
            throw new PdfRenderingException($"no pude abrir el navegador: {ex.Message}", ex);
        }

        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try {
            await process.WaitForExitAsync(deadline.Token);
        } catch(OperationCanceledException) {
            Kill(process);
            if(cancellationToken.IsCancellationRequested) {
                throw;
            }

            throw new PdfRenderingException($"el navegador tardó más de {(int)timeout.TotalSeconds} s en armar el PDF.");
        }
    }

    private void Kill(Process process) {
        try {
            process.Kill(entireProcessTree: true);
        } catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) {
            _logger.LogWarning("No pude cerrar el navegador que armaba un PDF: {Error}", ex.Message);
        }
    }

    private static async Task<byte[]> ReadPdfAsync(string pdfPath, long maxBytes, CancellationToken cancellationToken) {
        var info = new FileInfo(pdfPath);
        if(!info.Exists || info.Length == 0) {
            throw new PdfRenderingException("el navegador terminó sin generar el PDF.");
        }

        if(info.Length > maxBytes) {
            throw new PdfRenderingException($"el PDF quedó de {info.Length / (1024 * 1024)} MB, más que el tope de {maxBytes / (1024 * 1024)} MB.");
        }

        var bytes = await File.ReadAllBytesAsync(pdfPath, cancellationToken);
        if(!bytes.AsSpan().StartsWith("%PDF-"u8)) {
            throw new PdfRenderingException("el navegador generó un archivo que no es un PDF.");
        }

        return bytes;
    }

    private async Task DeleteAsync(string workDir) {
        for(var attempt = 1; ; attempt++) {
            try {
                if(Directory.Exists(workDir)) {
                    Directory.Delete(workDir, recursive: true);
                }

                return;
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                if(attempt >= _cleanupAttempts) {
                    _logger.LogWarning("No pude borrar la carpeta temporal del PDF {Folder}: {Error}", workDir, ex.Message);
                    return;
                }

                await Task.Delay(_cleanupPause);
            }
        }
    }
}
