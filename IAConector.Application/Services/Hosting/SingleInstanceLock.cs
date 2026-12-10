using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Candado de instancia única: el archivo queda abierto, sin compartir la escritura, mientras viva el proceso. Lo
/// suelta el sistema operativo aunque el proceso muera de golpe, así que nunca queda un candado huérfano.
/// En Windows se comparte la lectura para que otra instancia (o una persona) pueda ver el PID del dueño; en Linux
/// tiene que ser FileShare.None, porque .NET solo toma un flock exclusivo con ese modo.
/// </summary>
public sealed class SingleInstanceLock : IDisposable {

    public const int AnotherInstanceExitCode = 3;

    private const string PidKey = "pid=";

    private static readonly FileShare HolderShare = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    private readonly FileStream _stream;

    private SingleInstanceLock(FileStream stream) {
        _stream = stream;
    }

    public string FilePath => _stream.Name;

    public static string ResolvePath(string? configuredPath) {
        if(!string.IsNullOrWhiteSpace(configuredPath)) {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configuredPath));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, "IAConector", "iaconector.lock");
    }

    public static bool TryAcquire(string path, [NotNullWhen(true)] out SingleInstanceLock? instanceLock, out int? ownerProcessId) {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        FileStream stream;
        try {
            stream = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, HolderShare);
        } catch(IOException ex) when(ex is not (DirectoryNotFoundException or PathTooLongException or FileNotFoundException)) {
            instanceLock = null;
            ownerProcessId = ReadOwnerProcessId(fullPath);
            return false;
        }

        WriteOwner(stream);
        instanceLock = new SingleInstanceLock(stream);
        ownerProcessId = Environment.ProcessId;
        return true;
    }

    public void Dispose() {
        _stream.Dispose();
    }

    private static void WriteOwner(FileStream stream) {
        var started = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture);
        var content = Encoding.UTF8.GetBytes($"{PidKey}{Environment.ProcessId}\nstarted={started}\n");
        stream.SetLength(0);
        stream.Write(content);
        stream.Flush(true);
    }

    private static int? ReadOwnerProcessId(string path) {
        try {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            while(reader.ReadLine() is { } line) {
                if(line.StartsWith(PidKey, StringComparison.Ordinal) && int.TryParse(line[PidKey.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var pid)) {
                    return pid;
                }
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }

        return null;
    }
}
