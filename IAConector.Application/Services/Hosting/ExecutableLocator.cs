namespace IAConector.Application.Services.Hosting;

public static class ExecutableLocator {

    private const string _defaultPathExt = ".COM;.EXE;.BAT;.CMD";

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

    public static bool IsWindowsScriptShim(string path) {
        var extension = Path.GetExtension(path);
        return extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] Extensions(string name, string? pathExt) {
        var fromPathExt = (string.IsNullOrWhiteSpace(pathExt) ? _defaultPathExt : pathExt)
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
