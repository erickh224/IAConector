namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Busca un programa en el PATH como lo haría la terminal: en Windows prueba las extensiones de PATHEXT; en macOS y Linux
/// exige que el archivo sea ejecutable. Sirve para que el setup guarde la ruta completa de herdr y claude: el arranque
/// automático (launchd, systemd, Programador de tareas) no siempre ve el mismo PATH que tu terminal.
/// </summary>
public static class ExecutableLocator {

    private const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD";

    public static string? Find(string name) {
        return Find(name, Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable("PATHEXT"));
    }

    internal static string? Find(string name, string? pathVariable, bool isWindows, string? pathExt) {
        if(string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(pathVariable)) {
            return null;
        }

        var separator = isWindows ? ';' : ':';
        var extensions = isWindows ? Extensions(name, pathExt) : [string.Empty];
        foreach(var directory in pathVariable.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            foreach(var extension in extensions) {
                string candidate;
                try {
                    candidate = Path.Combine(directory.Trim('"'), name + extension);
                } catch(ArgumentException) {
                    break;
                }

                if(IsExecutableFile(candidate, isWindows)) {
                    return Path.GetFullPath(candidate);
                }
            }
        }

        return null;
    }

    /// <summary>Un .cmd o .bat no se puede lanzar directo sin pasar por cmd.exe: IAConector no lo usaría.</summary>
    public static bool IsWindowsScriptShim(string path) {
        var extension = Path.GetExtension(path);
        return extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] Extensions(string name, string? pathExt) {
        var fromPathExt = (string.IsNullOrWhiteSpace(pathExt) ? DefaultPathExt : pathExt)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(extension => extension.ToLowerInvariant())
            .ToArray();
        return Path.HasExtension(name) ? [string.Empty, .. fromPathExt] : fromPathExt;
    }

    private static bool IsExecutableFile(string path, bool isWindows) {
        if(!File.Exists(path)) {
            return false;
        }

        if(isWindows || OperatingSystem.IsWindows()) {
            return true;
        }

        const UnixFileMode anyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        return (File.GetUnixFileMode(path) & anyExecute) != 0;
    }
}
