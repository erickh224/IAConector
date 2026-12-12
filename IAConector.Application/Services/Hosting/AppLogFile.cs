namespace IAConector.Application.Services.Hosting;

public static class AppLogFile {

    public const string FileName = "iaconector.log";

    public const string PathVariable = "IACONECTOR_LOG";

    public const long MaxFileBytes = 5 * 1024 * 1024;

    public const int RetainedFiles = 5;

    private const UnixFileMode _ownerOnlyDirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void PrepareDirectory(string path) {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if(OperatingSystem.IsWindows()) {
            Directory.CreateDirectory(directory);
            return;
        }

        if(!Directory.Exists(directory)) {
            Directory.CreateDirectory(directory, _ownerOnlyDirectoryMode);
        }

        if(File.GetUnixFileMode(directory) != _ownerOnlyDirectoryMode) {
            File.SetUnixFileMode(directory, _ownerOnlyDirectoryMode);
        }
    }

    public static string DefaultPath() {
        var configured = Environment.GetEnvironmentVariable(PathVariable);
        if(!string.IsNullOrWhiteSpace(configured)) {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, "IAConector", "logs", FileName);
    }

    public static string? Latest(string path) {
        var directory = Path.GetDirectoryName(path);
        if(directory == null || !Directory.Exists(directory)) {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        return new DirectoryInfo(directory).EnumerateFiles(name + "*" + extension)
            .Where(f => f.Name == name + extension || f.Name.StartsWith(name + "_", StringComparison.Ordinal))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f => f.FullName)
            .FirstOrDefault();
    }

    public static IReadOnlyList<string> Tail(string file, int count) {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var lines = new Queue<string>(count + 1);
        while(reader.ReadLine() is { } line) {
            lines.Enqueue(line);
            if(lines.Count > count) {
                lines.Dequeue();
            }
        }

        return lines.ToList();
    }
}
