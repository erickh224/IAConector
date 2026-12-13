using System.Globalization;

namespace IAConector.Application.Services.Hosting;

public sealed record RunningSupervisor(bool Held, int? ProcessId);

public static class SupervisorLock {

    private const string _suffix = "-supervisor";
    private const string _pidExtension = ".pid";

    public static string PathFor(string instanceLockPath) {
        var full = Path.GetFullPath(instanceLockPath);
        var name = Path.GetFileNameWithoutExtension(full) + _suffix + Path.GetExtension(full);
        return Path.Combine(Path.GetDirectoryName(full)!, name);
    }

    public static string PidPathFor(string instanceLockPath) {
        return Path.ChangeExtension(PathFor(instanceLockPath), _pidExtension);
    }

    public static bool TryAcquire(string instanceLockPath, out SingleInstanceLock? heldLock, out int? ownerProcessId) {
        if(!SingleInstanceLock.TryAcquire(PathFor(instanceLockPath), out heldLock, out ownerProcessId)) {
            ownerProcessId ??= ReadPid(PidPathFor(instanceLockPath));
            return false;
        }

        WritePid(PidPathFor(instanceLockPath));
        return true;
    }

    public static RunningSupervisor Find(string instanceLockPath) {
        if(!SingleInstanceLock.IsHeld(PathFor(instanceLockPath), out var owner)) {
            return new RunningSupervisor(false, null);
        }

        return new RunningSupervisor(true, owner ?? ReadPid(PidPathFor(instanceLockPath)));
    }

    private static void WritePid(string path) {
        try {
            File.WriteAllText(path, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return;
        }
    }

    private static int? ReadPid(string path) {
        try {
            return int.TryParse(File.ReadAllText(path).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ? pid : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }
}