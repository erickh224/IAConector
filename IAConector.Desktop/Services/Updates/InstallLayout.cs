using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services.Updates;

public static class InstallLayout {

    public const string PackId = "IAConectorApp";
    public const string Title = "IAConector Desktop";
    public const string MainExecutable = "iaconector-desktop.exe";
    public const string BotExecutableName = "iaconector.exe";
    public const string ContentFolder = "current";

    public static string DefaultRoot(string localAppData) {
        return Path.Combine(localAppData, PackId);
    }

    public static string ContentDirectory(string root) {
        return Path.Combine(root, ContentFolder);
    }

    public static string BotExecutable(string root) {
        return Path.Combine(ContentDirectory(root), BotExecutableName);
    }

    public static IReadOnlyList<string> ProtectedFolders(BotLocations locations) {
        string[] folders = [
            locations.DataDirectory,
            Path.GetDirectoryName(locations.UserConfigFile)!,
            Path.GetDirectoryName(locations.LogFile)!,
            Path.GetDirectoryName(locations.InstanceLockFile)!
        ];
        return folders.Select(Normalize).Distinct(PathComparer).ToList();
    }

    public static IReadOnlyList<string> FoldersAtRisk(string installRoot, BotLocations locations) {
        return ProtectedFolders(locations).Where(folder => Overlaps(installRoot, folder)).ToList();
    }

    public static bool Overlaps(string first, string second) {
        var a = Normalize(first);
        var b = Normalize(second);
        return IsSameOrInside(a, b) || IsSameOrInside(b, a);
    }

    public static bool IsInside(string path, string folder) {
        return IsSameOrInside(Normalize(path), Normalize(folder));
    }

    private static StringComparer PathComparer => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static string Normalize(string path) {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    private static bool IsSameOrInside(string path, string folder) {
        if(string.Equals(path, folder, PathComparison)) {
            return true;
        }

        var prefix = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathComparison);
    }
}