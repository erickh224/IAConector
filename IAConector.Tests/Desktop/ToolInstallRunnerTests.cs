using System.Diagnostics;
using AwesomeAssertions;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ToolInstallRunnerTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-tests", "tool-install", Guid.NewGuid().ToString("N"));

    private string PidFile => Path.Combine(_dir, "pid.txt");

    public void Dispose() {
        if(ReadPid() is { } pid) {
            try {
                using var leftover = Process.GetProcessById(pid);
                leftover.Kill(entireProcessTree: true);
            } catch(ArgumentException) {
            } catch(InvalidOperationException) {
            }
        }

        if(Directory.Exists(_dir)) {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public async Task An_installer_that_runs_past_the_timeout_is_stopped_instead_of_left_running_hidden() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        Directory.CreateDirectory(_dir);
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var script = $"$PID | Set-Content -LiteralPath '{PidFile}'; Start-Sleep -Seconds 60";
        var plan = new ToolInstallPlan("herdr", "herdr", powershell, ["-NoProfile", "-Command", script], script, "https://herdr.dev/tui/docs/install/");

        var result = await new ToolInstallRunner(TimeSpan.FromSeconds(5)).RunAsync(plan);

        result.ExitCode.Should().Be(-1);
        result.Output.Should().Contain("no terminó");
        var pid = ReadPid();
        pid.Should().NotBeNull();
        IsRunning(pid!.Value).Should().BeFalse();
    }

    private int? ReadPid() {
        return File.Exists(PidFile) && int.TryParse(File.ReadAllText(PidFile).Trim(), out var pid) ? pid : null;
    }

    private static bool IsRunning(int pid) {
        try {
            using var process = Process.GetProcessById(pid);
            return !process.WaitForExit(TimeSpan.FromSeconds(5));
        } catch(ArgumentException) {
            return false;
        }
    }
}
