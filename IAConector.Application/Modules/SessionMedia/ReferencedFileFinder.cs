using System.Text;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.SessionMedia;

internal sealed record ReferencedFile(string Path, string MimeType, OutboundChatFileKind Kind, long SizeBytes);

/// <summary>
/// Imágenes y PDF locales que menciona una respuesta: en Markdown (<c>![x](docs/a.png)</c>), entre comillas o backticks,
/// o sueltas. Solo valen los que existen dentro de la carpeta permitida o de la sesión, ya resuelta la ruta real (sin
/// <c>..</c> ni enlaces que salgan), de hasta <see cref="MaxFileBytes"/> y cuyo contenido es de verdad del tipo que dice
/// la extensión: renombrar un archivo a .png no lo saca por el chat.
/// </summary>
internal static partial class ReferencedFileFinder {

    public const int MaxFiles = 5;
    public const long MaxFileBytes = 10L * 1024 * 1024;

    private const string Extensions = "png|jpe?g|gif|webp|pdf";

    public static IReadOnlyList<ReferencedFile> Find(string answer, string? sessionFolder, string? allowedRoot) {
        if(string.IsNullOrWhiteSpace(answer)) {
            return [];
        }

        var roots = new[] { allowedRoot, sessionFolder }
            .Where(folder => !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            .Select(folder => SessionFilePaths.ResolveReal(folder!))
            .OfType<string>()
            .ToList();
        if(roots.Count == 0) {
            return [];
        }

        var found = new List<ReferencedFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var candidate in Candidates(answer)) {
            if(found.Count >= MaxFiles) {
                break;
            }

            var full = Resolve(candidate, sessionFolder);
            var real = full == null ? null : SessionFilePaths.ResolveReal(full);
            if(real == null || !roots.Any(root => SessionFilePaths.IsUnder(real, root)) || !seen.Add(real)) {
                continue;
            }

            var file = Describe(real);
            if(file != null) {
                found.Add(file);
            }
        }

        return found;
    }

    private static IEnumerable<string> Candidates(string answer) {
        return new[] { MarkdownLink(), Quoted(), AbsoluteWindows(), Relative() }
            .SelectMany(pattern => pattern.Matches(answer))
            .OrderBy(match => match.Index)
            .Select(match => match.Groups["path"].Value.Trim());
    }

    private static string? Resolve(string raw, string? sessionFolder) {
        var text = raw.Trim().TrimStart('<').TrimEnd('>');
        if(text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) {
            if(!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !uri.IsFile) {
                return null;
            }

            text = uri.LocalPath;
        } else if(text.Contains("://", StringComparison.Ordinal)) {
            return null;
        }

        if(GitBashDrive().Match(text) is { Success: true } drive) {
            text = $"{drive.Groups["drive"].Value}:/{drive.Groups["rest"].Value}";
        }

        try {
            if(Path.IsPathFullyQualified(text)) {
                return WithoutStreams(Path.GetFullPath(text));
            }

            if(Path.IsPathRooted(text) || string.IsNullOrWhiteSpace(sessionFolder)) {
                return null;
            }

            return WithoutStreams(Path.GetFullPath(Path.Combine(sessionFolder, text)));
        } catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException) {
            return null;
        }
    }

    /// <summary>Un «:» más allá de la letra de unidad nombra un flujo alterno de NTFS, no un archivo.</summary>
    private static string? WithoutStreams(string path) {
        return path.IndexOf(':', 2) >= 0 ? null : path;
    }

    private static ReferencedFile? Describe(string path) {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var (mime, kind) = extension switch {
            ".png" => ("image/png", OutboundChatFileKind.Photo),
            ".jpg" or ".jpeg" => ("image/jpeg", OutboundChatFileKind.Photo),
            ".webp" => ("image/webp", OutboundChatFileKind.Photo),
            ".gif" => ("image/gif", OutboundChatFileKind.Document),
            ".pdf" => ("application/pdf", OutboundChatFileKind.Document),
            _ => (string.Empty, OutboundChatFileKind.Document)
        };
        if(mime.Length == 0) {
            return null;
        }

        try {
            var info = new FileInfo(path);
            if(!info.Exists || info.Length == 0 || info.Length > MaxFileBytes || !HasSignature(path, extension)) {
                return null;
            }

            return new ReferencedFile(path, mime, kind, info.Length);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private static bool HasSignature(string path, string extension) {
        var header = new byte[12];
        int read;
        using(var stream = File.OpenRead(path)) {
            read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        }

        var ascii = Encoding.ASCII.GetString(header, 0, read);
        return extension switch {
            ".png" => read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".gif" => ascii.StartsWith("GIF87a", StringComparison.Ordinal) || ascii.StartsWith("GIF89a", StringComparison.Ordinal),
            ".webp" => read >= 12 && ascii.StartsWith("RIFF", StringComparison.Ordinal) && ascii[8..12] == "WEBP",
            ".pdf" => ascii.StartsWith("%PDF-", StringComparison.Ordinal),
            _ => false
        };
    }

    [GeneratedRegex(@"!?\[[^\]\n]*\]\(\s*(?<path><?[^)>\n]+?>?)(?:\s+""[^""\n]*"")?\s*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"[`""'](?<path>[^`""'\n<>|*?]+?\.(?:" + Extensions + @"))[`""']", RegexOptions.IgnoreCase)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"(?<![\w\\])(?<path>[A-Za-z]:[\\/][^\s`""'<>|*?()\[\]]*?\.(?:" + Extensions + @"))(?!\w)", RegexOptions.IgnoreCase)]
    private static partial Regex AbsoluteWindows();

    [GeneratedRegex(@"(?<![\p{L}\p{N}_/\\:.~-])(?<path>(?:\.{1,2}[\\/])?[\p{L}\p{N}_.-]+(?:[\\/][\p{L}\p{N}_.-]+)*\.(?:" + Extensions + @"))(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    [GeneratedRegex(@"^/(?<drive>[A-Za-z])/(?<rest>.*)$")]
    private static partial Regex GitBashDrive();
}
