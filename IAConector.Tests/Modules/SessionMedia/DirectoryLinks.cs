using System.Diagnostics;

namespace IAConector.Tests.Modules.SessionMedia;

internal static class DirectoryLinks {

    /// <summary>Un symlink pide privilegios en Windows; una junction no. False si no se puede ninguno: la prueba no aplica.</summary>
    public static bool TryCreate(string link, string target) {
        try {
            Directory.CreateSymbolicLink(link, target);
            return true;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }

        if(!OperatingSystem.IsWindows()) {
            return false;
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach(var argument in new[] { "/c", "mklink", "/J", link, target }) {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit(10_000);
        return process.ExitCode == 0 && Directory.Exists(link);
    }
}
