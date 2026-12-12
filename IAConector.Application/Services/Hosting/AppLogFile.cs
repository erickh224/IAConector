namespace IAConector.Application.Services.Hosting;

/// <summary>
/// El log propio del bot, el mismo en Windows, macOS y Linux, lo lance quien lo lance (la terminal, el IDE, la tarea
/// programada, launchd o systemd): iaconector.log en la carpeta logs de la carpeta local de IAConector. Pasados
/// <see cref="MaxFileBytes"/> sigue en iaconector_001.log, iaconector_002.log…, y solo quedan los últimos
/// <see cref="RetainedFiles"/> archivos.
/// </summary>
public static class AppLogFile {

    public const string FileName = "iaconector.log";

    public const long MaxFileBytes = 5 * 1024 * 1024;

    public const int RetainedFiles = 5;

    private const UnixFileMode OwnerOnlyDirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>
    /// Crea la carpeta del log antes que el log mismo. En macOS y Linux queda solo para el dueño, aunque ya existiera:
    /// el log trae ids y textos de los chats y el umask dejaría los archivos legibles por otros usuarios del equipo.
    /// </summary>
    public static void PrepareDirectory(string path) {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if(OperatingSystem.IsWindows()) {
            Directory.CreateDirectory(directory);
            return;
        }

        if(!Directory.Exists(directory)) {
            Directory.CreateDirectory(directory, OwnerOnlyDirectoryMode);
        }

        if(File.GetUnixFileMode(directory) != OwnerOnlyDirectoryMode) {
            File.SetUnixFileMode(directory, OwnerOnlyDirectoryMode);
        }
    }

    public static string DefaultPath() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, "IAConector", "logs", FileName);
    }

    /// <summary>El archivo en el que escribe ahora: el más reciente entre iaconector.log e iaconector_NNN.log; null si todavía no hay ninguno.</summary>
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

    /// <summary>Las últimas <paramref name="count"/> líneas, aunque el bot lo tenga abierto.</summary>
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
