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

    private const int ErrorSharingViolation = 32;

    private const int ErrorLockViolation = 33;

    private static readonly FileShare HolderShare = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    private readonly FileStream _stream;

    private SingleInstanceLock(FileStream stream) {
        _stream = stream;
    }

    public string FilePath => _stream.Name;

    /// <summary>
    /// Una ruta relativa se resuelve contra la carpeta por defecto del candado, no contra el directorio actual: este
    /// cambia según quién lance el bot (arranque automático, IDE, comando iaconector) y cada uno tomaría un archivo distinto.
    /// </summary>
    public static string ResolvePath(string? configuredPath) {
        var directory = DefaultDirectory();
        if(string.IsNullOrWhiteSpace(configuredPath)) {
            return Path.Combine(directory, "iaconector.lock");
        }

        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configuredPath), directory);
    }

    public static bool TryAcquire(string path, [NotNullWhen(true)] out SingleInstanceLock? instanceLock, out int? ownerProcessId) {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        FileStream stream;
        try {
            stream = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, HolderShare);
        } catch(IOException ex) when(IsHeldByAnotherProcess(ex)) {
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

    /// <summary>
    /// Si otro proceso tiene el candado tomado, sin tomarlo: abrir el archivo sin compartir falla solo mientras alguien
    /// lo tiene, así que un archivo que dejó un bot detenido no cuenta. El PID sale del archivo en Windows; en macOS y
    /// Linux el dueño no deja leerlo y queda null.
    /// </summary>
    public static bool IsHeld(string path, out int? ownerProcessId) {
        var fullPath = Path.GetFullPath(path);
        ownerProcessId = null;
        try {
            using var probe = new FileStream(fullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        } catch(IOException ex) when(ex is FileNotFoundException or DirectoryNotFoundException) {
            return false;
        } catch(IOException ex) when(IsHeldByAnotherProcess(ex)) {
            ownerProcessId = ReadOwnerProcessId(fullPath);
            return true;
        } catch(UnauthorizedAccessException) {
            return false;
        }
    }

    /// <summary>
    /// Solo una violación de uso compartido o de bloqueo significa que otro proceso tiene el candado. Cualquier otro
    /// error de E/S (unidad no disponible, error del dispositivo) se propaga: el proceso cae con un código distinto de
    /// 3 y el arranque automático lo reintenta en vez de rendirse. En Unix el candado es un flock y su fallo llega como
    /// IOException sin un código de Windows.
    /// </summary>
    internal static bool IsHeldByAnotherProcess(IOException exception) {
        if(OperatingSystem.IsWindows()) {
            return (exception.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation;
        }

        return exception is not (DirectoryNotFoundException or PathTooLongException or FileNotFoundException);
    }

    private static string DefaultDirectory() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, "IAConector");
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
