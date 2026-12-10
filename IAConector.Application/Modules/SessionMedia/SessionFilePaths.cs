using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.SessionMedia;

/// <summary>Rutas de archivos que entran y salen por el chat: siempre se comparan ya resueltas, sin <c>..</c> ni enlaces.</summary>
internal static partial class SessionFilePaths {

    private const int MaxLinkDepth = 8;
    private const int MaxBaseNameChars = 60;
    private const int MaxExtensionChars = 12;

    /// <summary>
    /// La ruta real: sin <c>..</c> y con cada enlace simbólico o junction del camino reemplazado por su destino, para que
    /// un enlace dentro de la carpeta permitida no sirva de salida. Null si un enlace no se puede resolver.
    /// </summary>
    public static string? ResolveReal(string path) {
        return ResolveReal(path, 0);
    }

    private static string? ResolveReal(string path, int depth) {
        if(depth > MaxLinkDepth || string.IsNullOrWhiteSpace(path)) {
            return null;
        }

        string full;
        try {
            full = Path.GetFullPath(path);
        } catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException) {
            return null;
        }

        var root = Path.GetPathRoot(full);
        if(string.IsNullOrEmpty(root)) {
            return null;
        }

        var current = root;
        foreach(var part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)) {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if(info.LinkTarget == null) {
                continue;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            var resolved = target == null ? null : ResolveReal(target.FullName, depth + 1);
            if(resolved == null) {
                return null;
            }

            current = resolved;
        }

        return current;
    }

    public static bool IsUnder(string path, string root) {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(root);
        var normalizedPath = Path.TrimEndingDirectorySeparator(path);
        return normalizedPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Un nombre que no arma carpetas ni rutas: sin separadores ni caracteres reservados, sin puntos al borde y de largo acotado.</summary>
    public static string SafeFileName(string? name, string fallback) {
        var raw = (name ?? string.Empty).Replace('/', '\\');
        var lastSegment = raw[(raw.LastIndexOf('\\') + 1)..];
        var cleaned = ReservedChars().Replace(lastSegment, "_").Trim().Trim('.', ' ');
        var extension = Path.GetExtension(cleaned);
        if(extension.Length > MaxExtensionChars || extension.Length == 1) {
            extension = string.Empty;
        }

        var baseName = Cut(Path.GetFileNameWithoutExtension(cleaned).Trim().Trim('.', ' '), MaxBaseNameChars);
        if(baseName.Length == 0) {
            baseName = fallback;
        }

        return baseName + extension;
    }

    private static string Cut(string text, int maxChars) {
        if(text.Length <= maxChars) {
            return text;
        }

        var end = char.IsHighSurrogate(text[maxChars - 1]) ? maxChars - 1 : maxChars;
        return text[..end].TrimEnd();
    }

    [GeneratedRegex(@"[\u0000-\u001f<>:""\\|?*]+")]
    private static partial Regex ReservedChars();
}
