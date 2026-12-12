namespace IAConector.Abstractions.Hosting;

public static class BotDataPaths {

    public const string FolderName = "IAConector";

    public const string DatabaseFileName = "iaconector.db";

    public const string DatabasePathKey = "Database:Path";

    public static string DefaultDirectory() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, FolderName);
    }

    public static string ResolveDatabase(string? configuredPath) {
        var directory = DefaultDirectory();
        if(string.IsNullOrWhiteSpace(configuredPath)) {
            return Path.Combine(directory, DatabaseFileName);
        }

        var expanded = Environment.ExpandEnvironmentVariables(configuredPath.Trim());
        if(expanded.StartsWith("~/", StringComparison.Ordinal)) {
            expanded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), expanded.TrimStart('~', '/'));
        }
        return Path.GetFullPath(expanded, directory);
    }
}
