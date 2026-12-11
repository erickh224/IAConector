namespace IAConector.Abstractions.Sandbox;

/// <summary>
/// Cómo se comparan rutas en el sistema donde corre el bot. Windows y macOS (APFS por defecto) no distinguen mayúsculas;
/// Linux sí: ahí <c>/home/ana/Repos</c> y <c>/home/ana/repos</c> son carpetas distintas, y compararlas sin mayúsculas
/// dejaría pasar una ruta que está fuera de la carpeta permitida.
/// </summary>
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

    /// <summary>True si <paramref name="path"/> es <paramref name="root"/> o está dentro; compara por carpeta completa, no por prefijo de texto.</summary>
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
