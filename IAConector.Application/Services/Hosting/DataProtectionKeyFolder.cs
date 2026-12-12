namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Las llaves que cifran los tokens de MCP. En Windows ASP.NET las guarda cifradas con DPAPI en %LOCALAPPDATA%; en macOS
/// y Linux van en claro en ~/.aspnet/DataProtection-Keys, así que esa carpeta queda solo para el usuario (700, archivos 600).
/// </summary>
public static class DataProtectionKeyFolder {

    private const UnixFileMode OwnerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>La carpeta por defecto de ASP.NET fuera de Windows; null en Windows o sin HOME.</summary>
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
