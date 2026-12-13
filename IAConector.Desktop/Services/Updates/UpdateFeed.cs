namespace IAConector.Desktop.Services.Updates;

public static class UpdateFeed {

    public const string SourceKey = "Updates:Source";
    public const string DefaultFolderName = "IAConector-actualizaciones";

    public static string Resolve(string? configured, string userProfile) {
        if(string.IsNullOrWhiteSpace(configured)) {
            return Path.Combine(userProfile, DefaultFolderName);
        }

        var expanded = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));
        if(expanded.StartsWith("~/", StringComparison.Ordinal) || expanded.StartsWith("~\\", StringComparison.Ordinal)) {
            expanded = Path.Combine(userProfile, expanded[2..]);
        }

        return Path.GetFullPath(expanded, userProfile);
    }
}