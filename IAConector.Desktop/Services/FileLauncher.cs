using System.ComponentModel;
using System.Diagnostics;

namespace IAConector.Desktop.Services;

public interface IFileLauncher {
    string? Open(string path);
}

internal sealed class FileLauncher : IFileLauncher {

    public string? Open(string path) {
        if(!File.Exists(path) && !Directory.Exists(path)) {
            return $"Todavía no existe {path}.";
        }

        var info = OperatingSystem.IsWindows() ? new ProcessStartInfo(path) { UseShellExecute = true }
            : OperatingSystem.IsMacOS() ? new ProcessStartInfo("open", [path])
            : new ProcessStartInfo("xdg-open", [path]);
        try {
            using var process = Process.Start(info);
            return null;
        } catch(Win32Exception ex) {
            return $"No pude abrir {path}: {ex.Message}";
        }
    }
}