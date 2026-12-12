using System.Text.RegularExpressions;
using IAConector.Abstractions.Sandbox;

namespace IAConector.Application.Modules.SessionMedia;

internal static partial class SessionFilePaths {

    private const int _maxLinkDepth = 8;
    private const int _maxBaseNameChars = 60;
    private const int _maxExtensionChars = 12;

    public static string? ResolveReal(string path) {
        return ResolveReal(path, 0);
    }

    private static string? ResolveReal(string path, int depth) {
        if(depth > _maxLinkDepth || string.IsNullOrWhiteSpace(path)) {
            return null;
        }

        string full;
        try {
            full = Path.GetFullPath(path);
        } catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException) {
            return null;
        }

        var root = Path.GetPathRoot(full);
        if(string.IsNullOrEmpty(root) || IsNetworkPath(full)) {
            return null;
        }

        var current = root;
        foreach(var part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)) {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if(info.LinkTarget == null) {
                continue;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: false);
            var resolved = target == null ? null : ResolveReal(target.FullName, depth + 1);
            if(resolved == null) {
                return null;
            }

            current = resolved;
        }

        return current;
    }

    public static bool IsNetworkPath(string path) {
        var trimmed = path.TrimStart();
        return trimmed.Length >= 2 && trimmed[0] is '\\' or '/' && trimmed[1] is '\\' or '/';
    }

    public static bool IsUnder(string path, string root) {
        return PathComparison.IsSameOrUnder(path, root);
    }

    public static string SafeFileName(string? name, string fallback) {
        var raw = (name ?? string.Empty).Replace('/', '\\');
        var lastSegment = raw[(raw.LastIndexOf('\\') + 1)..];
        var cleaned = ReservedChars().Replace(lastSegment, "_").Trim().Trim('.', ' ');
        var extension = Path.GetExtension(cleaned);
        if(extension.Length > _maxExtensionChars || extension.Length == 1) {
            extension = string.Empty;
        }

        var baseName = Cut(Path.GetFileNameWithoutExtension(cleaned).Trim().Trim('.', ' '), _maxBaseNameChars);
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
