using System.Text;
using Maxxa.Infra.Documents.Options;
using Maxxa.Shared.Abstractions.Knowledge;
using Microsoft.Extensions.Options;

namespace Maxxa.Infra.Documents;

public sealed class LocalKnowledgeStore : ILocalKnowledgeStore {

    private readonly IOptionsMonitor<LocalKnowledgeOptions> _options;

    public LocalKnowledgeStore(IOptionsMonitor<LocalKnowledgeOptions> options) {
        _options = options;
    }

    public bool IsEnabled => _options.CurrentValue.Enabled && !string.IsNullOrWhiteSpace(_options.CurrentValue.RootPath);

    public int MaxToolRounds => Math.Max(1, _options.CurrentValue.MaxToolRounds);

    public int MaxSendFilesPerTurn => Math.Max(1, _options.CurrentValue.MaxSendFilesPerTurn);

    public Task<IReadOnlyList<LocalDocumentInfo>> ListAsync(string? relativeDirectory = null, CancellationToken cancellationToken = default) {
        EnsureEnabled();
        var root = GetRootFullPath();
        var options = _options.CurrentValue;
        var target = ResolveDirectory(root, relativeDirectory, options);
        var results = new List<LocalDocumentInfo>();

        foreach(var directory in Directory.EnumerateDirectories(target).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)) {
            cancellationToken.ThrowIfCancellationRequested();
            if(results.Count >= options.MaxListEntries) {
                break;
            }

            if(IsHiddenPlaybookPath(root, directory, options)) {
                continue;
            }

            results.Add(new LocalDocumentInfo {
                RelativePath = ToRelativePath(root, directory) + "/",
                IsDirectory = true
            });
        }

        foreach(var file in Directory.EnumerateFiles(target).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)) {
            cancellationToken.ThrowIfCancellationRequested();
            if(results.Count >= options.MaxListEntries) {
                break;
            }

            if(IsHiddenPlaybookPath(root, file, options)) {
                continue;
            }

            var info = new FileInfo(file);
            results.Add(new LocalDocumentInfo {
                RelativePath = ToRelativePath(root, file),
                IsDirectory = false,
                SizeBytes = info.Exists ? info.Length : null
            });
        }

        return Task.FromResult<IReadOnlyList<LocalDocumentInfo>>(results);
    }

    public async Task<IReadOnlyList<LocalDocumentSearchHit>> SearchAsync(string query, CancellationToken cancellationToken = default) {
        EnsureEnabled();
        if(string.IsNullOrWhiteSpace(query)) {
            throw new InvalidOperationException("La búsqueda requiere un texto (query).");
        }

        var root = GetRootFullPath();
        var options = _options.CurrentValue;
        var hits = new List<LocalDocumentSearchHit>();
        var needle = query.Trim();

        foreach(var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) {
            cancellationToken.ThrowIfCancellationRequested();
            if(hits.Count >= options.MaxSearchResults) {
                break;
            }

            var relative = ToRelativePath(root, file);
            if(IsHiddenPlaybookPath(root, file, options)) {
                continue;
            }

            if(relative.Contains(needle, StringComparison.OrdinalIgnoreCase)) {
                hits.Add(new LocalDocumentSearchHit {
                    RelativePath = relative,
                    MatchKind = "name",
                    Snippet = Path.GetFileName(file)
                });
                continue;
            }

            if(!IsAllowedTextExtension(file, options) || !IsWithinSizeLimit(file, options)) {
                continue;
            }

            string text;
            try {
                text = await File.ReadAllTextAsync(file, Encoding.UTF8, cancellationToken);
            } catch {
                continue;
            }

            var index = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if(index < 0) {
                continue;
            }

            hits.Add(new LocalDocumentSearchHit {
                RelativePath = relative,
                MatchKind = "content",
                Snippet = BuildSnippet(text, index, needle.Length)
            });
        }

        return hits;
    }

    public async Task<LocalDocumentContent> ReadAsync(string relativePath, CancellationToken cancellationToken = default) {
        EnsureEnabled();
        if(string.IsNullOrWhiteSpace(relativePath)) {
            throw new InvalidOperationException("Debes indicar la ruta relativa del documento.");
        }

        var root = GetRootFullPath();
        var options = _options.CurrentValue;
        var fullPath = ResolveFile(root, relativePath);
        EnsureNotHiddenPlaybook(root, fullPath, options);

        if(!File.Exists(fullPath)) {
            throw new FileNotFoundException($"No existe el archivo '{ToRelativePath(root, fullPath)}' dentro de IA-test.");
        }

        if(!IsAllowedTextExtension(fullPath, options)) {
            throw new InvalidOperationException($"El tipo de archivo '{Path.GetExtension(fullPath)}' no está permitido para lectura de texto.");
        }

        var size = new FileInfo(fullPath).Length;
        if(size > options.MaxFileSizeBytes) {
            throw new InvalidOperationException($"El archivo supera el tamaño máximo permitido ({options.MaxFileSizeBytes / 1024} KB).");
        }

        var text = await File.ReadAllTextAsync(fullPath, Encoding.UTF8, cancellationToken);
        var truncated = false;
        if(text.Length > options.MaxReadChars) {
            text = text[..options.MaxReadChars] + "\n\n[... contenido truncado ...]";
            truncated = true;
        }

        return new LocalDocumentContent {
            RelativePath = ToRelativePath(root, fullPath),
            Text = text,
            Truncated = truncated,
            SizeBytes = size
        };
    }

    public async Task<LocalDocumentFile> OpenFileAsync(string relativePath, CancellationToken cancellationToken = default) {
        EnsureEnabled();
        if(string.IsNullOrWhiteSpace(relativePath)) {
            throw new InvalidOperationException("Debes indicar la ruta relativa del archivo a enviar.");
        }

        var root = GetRootFullPath();
        var options = _options.CurrentValue;
        var fullPath = ResolveFile(root, relativePath);
        EnsureNotHiddenPlaybook(root, fullPath, options);

        if(!File.Exists(fullPath)) {
            throw new FileNotFoundException($"No existe el archivo '{ToRelativePath(root, fullPath)}' dentro de IA-test.");
        }

        if(Directory.Exists(fullPath)) {
            throw new InvalidOperationException("No se puede enviar una carpeta; indica un archivo.");
        }

        var size = new FileInfo(fullPath).Length;
        if(size > options.MaxSendFileSizeBytes) {
            throw new InvalidOperationException($"El archivo supera el tamaño máximo de envío ({options.MaxSendFileSizeBytes / (1024 * 1024)} MB).");
        }

        if(size <= 0) {
            throw new InvalidOperationException("El archivo está vacío.");
        }

        var bytes = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var fileName = Path.GetFileName(fullPath);

        return new LocalDocumentFile {
            RelativePath = ToRelativePath(root, fullPath),
            FileName = fileName,
            Content = bytes,
            SizeBytes = size,
            MimeType = GuessMimeType(fileName)
        };
    }

    private void EnsureEnabled() {
        if(!IsEnabled) {
            throw new InvalidOperationException("LocalKnowledge está deshabilitado o RootPath no está configurado.");
        }
    }

    private string GetRootFullPath() {
        var root = Path.GetFullPath(_options.CurrentValue.RootPath.Trim());
        if(!Directory.Exists(root)) {
            Directory.CreateDirectory(root);
        }

        return root;
    }

    private static string ResolveDirectory(string root, string? relativeDirectory, LocalKnowledgeOptions options) {
        if(string.IsNullOrWhiteSpace(relativeDirectory) || relativeDirectory is "." or "/" or "\\") {
            return root;
        }

        var full = Path.GetFullPath(Path.Combine(root, NormalizeRelative(relativeDirectory)));
        EnsureUnderRoot(root, full);
        EnsureNotHiddenPlaybook(root, full, options);
        if(!Directory.Exists(full)) {
            throw new DirectoryNotFoundException($"No existe la carpeta '{ToRelativePath(root, full)}' dentro de IA-test.");
        }

        return full;
    }

    private static string ResolveFile(string root, string relativePath) {
        var full = Path.GetFullPath(Path.Combine(root, NormalizeRelative(relativePath)));
        EnsureUnderRoot(root, full);
        return full;
    }

    private static string NormalizeRelative(string relativePath) {
        return relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
    }

    private static void EnsureUnderRoot(string root, string fullPath) {
        var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if(!fullPath.Equals(root, StringComparison.OrdinalIgnoreCase)
            && !fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidOperationException("Ruta fuera del sandbox IA-test.");
        }
    }

    private static void EnsureNotHiddenPlaybook(string root, string fullPath, LocalKnowledgeOptions options) {
        if(IsHiddenPlaybookPath(root, fullPath, options)) {
            throw new InvalidOperationException("La carpeta de guion del agente no está disponible como documento de usuario.");
        }
    }

    private static bool IsHiddenPlaybookPath(string root, string fullPath, LocalKnowledgeOptions options) {
        if(!options.HidePlaybookFromTools || string.IsNullOrWhiteSpace(options.PlaybookFolderName)) {
            return false;
        }

        var playbookDir = Path.GetFullPath(Path.Combine(root, options.PlaybookFolderName));
        var playbookPrefix = playbookDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.Equals(playbookDir, StringComparison.OrdinalIgnoreCase)
            || fullPath.StartsWith(playbookPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string ToRelativePath(string root, string fullPath) {
        var relative = Path.GetRelativePath(root, fullPath);
        return relative.Replace('\\', '/');
    }

    private static bool IsAllowedTextExtension(string filePath, LocalKnowledgeOptions options) {
        var extension = Path.GetExtension(filePath);
        return options.TextExtensions.Any(ext => ext.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsWithinSizeLimit(string filePath, LocalKnowledgeOptions options) {
        try {
            return new FileInfo(filePath).Length <= options.MaxFileSizeBytes;
        } catch {
            return false;
        }
    }

    private static string BuildSnippet(string text, int index, int matchLength) {
        const int radius = 80;
        var start = Math.Max(0, index - radius);
        var end = Math.Min(text.Length, index + matchLength + radius);
        var snippet = text[start..end].Replace('\r', ' ').Replace('\n', ' ');
        if(start > 0) {
            snippet = "…" + snippet;
        }

        if(end < text.Length) {
            snippet += "…";
        }

        return snippet;
    }

    private static string GuessMimeType(string fileName) {
        return Path.GetExtension(fileName).ToLowerInvariant() switch {
            ".txt" => "text/plain",
            ".md" or ".markdown" => "text/markdown",
            ".csv" => "text/csv",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".zip" => "application/zip",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            _ => "application/octet-stream"
        };
    }
}
