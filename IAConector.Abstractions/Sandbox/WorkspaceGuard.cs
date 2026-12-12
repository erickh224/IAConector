namespace IAConector.Abstractions.Sandbox;

public static class WorkspaceGuard {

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
        if(!PathComparison.IsSameOrUnder(fullPath, root)) {
            throw new UnauthorizedAccessException($"Ruta fuera del workspace permitido: '{fullPath}'.");
        }
    }

    public static string ToRelativePath(string root, string fullPath) {
        return Path.GetRelativePath(root, fullPath).Replace('\\', '/');
    }
}
