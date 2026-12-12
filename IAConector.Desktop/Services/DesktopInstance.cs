using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services;

internal sealed class DesktopInstance : IDisposable {

    public const string LockFileName = "iaconector-desktop.lock";

    public const string WakeFileName = "iaconector-desktop.wake";

    private readonly SingleInstanceLock _lock;
    private readonly string _wakePath;
    private FileSystemWatcher? _watcher;

    private DesktopInstance(SingleInstanceLock heldLock, string wakePath) {
        _lock = heldLock;
        _wakePath = wakePath;
    }

    public static DesktopInstance? TryClaim(string folder) {
        var lockPath = Path.Combine(folder, LockFileName);
        var wakePath = Path.Combine(folder, WakeFileName);
        if(SingleInstanceLock.TryAcquire(lockPath, out var held, out _)) {
            return new DesktopInstance(held, wakePath);
        }

        try {
            File.WriteAllText(wakePath, DateTimeOffset.UtcNow.ToString("O"));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }

        return null;
    }

    public void OnWake(Action wake) {
        _watcher = new FileSystemWatcher(Path.GetDirectoryName(_wakePath)!, Path.GetFileName(_wakePath)) {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime
        };
        _watcher.Changed += (_, _) => wake();
        _watcher.Created += (_, _) => wake();
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose() {
        _watcher?.Dispose();
        _lock.Dispose();
    }
}