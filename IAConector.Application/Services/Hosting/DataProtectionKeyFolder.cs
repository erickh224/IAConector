namespace IAConector.Application.Services.Hosting;

public static class DataProtectionKeyFolder {

    private const UnixFileMode OwnerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static string? DefaultUnixPath(Func<string, string?> getEnvironmentVariable) {
        if(OperatingSystem.IsWindows()) {
            return null;
        }

        var home = getEnvironmentVariable("HOME");
        return string.IsNullOrWhiteSpace(home) ? null : Path.Combine(home, ".aspnet", "DataProtection-Keys");
    }

    public static void RestrictToOwner(string directory) {
        if(OperatingSystem.IsWindows()) {
            return;
        }

        if(!Directory.Exists(directory)) {
            Directory.CreateDirectory(directory, OwnerOnlyDirectory);
            return;
        }

        File.SetUnixFileMode(directory, OwnerOnlyDirectory);
        foreach(var file in Directory.EnumerateFiles(directory)) {
            File.SetUnixFileMode(file, OwnerOnlyFile);
        }
    }
}
