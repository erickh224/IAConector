namespace Maxxa.Shared.Abstractions.Sandbox;

/// <summary>
/// Confinamiento de rutas: cualquier argumento que parezca un path (de una tool nativa o de un
/// MCP local) se canonicaliza y se valida contra un root — nunca se confía en la ruta tal cual
/// la mandó el modelo. Un <c>../../..</c> se rechaza acá, antes de llegar a cualquier I/O real.
/// </summary>
public static class WorkspaceGuard {

    /// <summary>Resuelve <paramref name="relativePath"/> contra <paramref name="root"/> y tira si el resultado queda fuera del root.</summary>
    public static string ResolveWithinRoot(string root, string? relativePath) {
        var rootFull = Path.GetFullPath(root);
        if(string.IsNullOrWhiteSpace(relativePath) || relativePath is "." or "/" or "\\") {
            return rootFull;
        }

        var full = Path.GetFullPath(Path.Combine(rootFull, NormalizeRelative(relativePath)));
        EnsureUnderRoot(rootFull, full);
        return full;
    }

    public static string NormalizeRelative(string relativePath) {
        return relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
    }

    public static void EnsureUnderRoot(string root, string fullPath) {
        var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if(!fullPath.Equals(root, StringComparison.OrdinalIgnoreCase) && !fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) {
            throw new UnauthorizedAccessException($"Ruta fuera del workspace permitido: '{fullPath}'.");
        }
    }

    public static string ToRelativePath(string root, string fullPath) {
        return Path.GetRelativePath(root, fullPath).Replace('\\', '/');
    }
}
