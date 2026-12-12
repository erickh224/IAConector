namespace IAConector.Abstractions.Sandbox;

public static class PathComparison {

    public static bool IsCaseSensitive { get; } = !OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsMacCatalyst();

    public static StringComparison Comparison => IsCaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static StringComparer Comparer => IsCaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public static bool AreSame(string a, string b) {
        return AreSame(a, b, Comparison);
    }

    public static bool AreSame(string a, string b, StringComparison comparison) {
        return string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), comparison);
    }

    public static bool IsSameOrUnder(string path, string root) {
        return IsSameOrUnder(path, root, Comparison);
    }

    public static bool IsSameOrUnder(string path, string root, StringComparison comparison) {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(root);
        var normalizedPath = Path.TrimEndingDirectorySeparator(path);
        var prefix = Path.EndsInDirectorySeparator(normalizedRoot) ? normalizedRoot : normalizedRoot + Path.DirectorySeparatorChar;
        return normalizedPath.Equals(normalizedRoot, comparison) || normalizedPath.StartsWith(prefix, comparison);
    }
}
