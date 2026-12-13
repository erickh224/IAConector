using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace IAConector.Application.Services.Hosting;

public sealed record ServiceStepOutcome(bool Succeeded, string? Problem = null) {
    public static ServiceStepOutcome Done { get; } = new(true);

    public static ServiceStepOutcome Failed(string? problem) {
        return new ServiceStepOutcome(false, problem);
    }
}

public sealed record RunningBot(bool Held, int? ProcessId);

public static class BotServiceControl {

    public const string BotProcessName = "iaconector";

    private static readonly TimeSpan _exitWait = TimeSpan.FromSeconds(15);

    public static ServiceHost CurrentHost(string botExecutablePath) {
        var platform = UserConfigFile.CurrentPlatform;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var definition = platform switch {
            UserConfigPlatform.Windows => string.Empty,
            UserConfigPlatform.MacOS => Path.Combine(home, "Library", "LaunchAgents", $"{AutostartNames.LaunchdLabel}.plist"),
            _ => Path.Combine(XdgConfigHome(home), "systemd", "user", AutostartNames.SystemdUnit)
        };
        return new ServiceHost(platform, Environment.SystemDirectory, botExecutablePath, definition, platform == UserConfigPlatform.MacOS ? GetEffectiveUserId() : 0);
    }

    public static RunningBot FindRunningBot(string lockPath) {
        if(!SingleInstanceLock.IsHeld(lockPath, out var owner)) {
            return new RunningBot(false, null);
        }

        if(owner != null) {
            return new RunningBot(true, owner);
        }

        var supervisor = SupervisorLock.Find(lockPath).ProcessId;
        var candidates = Process.GetProcessesByName(BotProcessName)
            .Select(p => {
                using(p) {
                    return p.Id;
                }
            })
            .Where(id => id != Environment.ProcessId && id != supervisor)
            .Distinct()
            .ToList();
        return new RunningBot(true, candidates.Count == 1 ? candidates[0] : null);
    }

    public static RunningSupervisor FindRunningSupervisor(string lockPath) {
        return SupervisorLock.Find(lockPath);
    }

    public static async Task<bool> IsAutostartInstalledAsync(ServiceHost host) {
        return (await GetAutostartStatusAsync(host)).Installed;
    }

    public static Task<AutostartStatus> GetAutostartStatusAsync(ServiceHost host, CancellationToken cancellationToken = default) {
        return AutostartStatusReader.ReadAsync(host, SystemCommands.Instance, cancellationToken);
    }

    public static AutostartRequest AutostartRequestFor(ServiceHost host, string lockPath) {
        var supervisor = FindRunningSupervisor(lockPath).ProcessId;
        var bot = FindRunningBot(lockPath).ProcessId;
        var temporary = Path.Combine(Path.GetTempPath(), $"iaconector-autostart-{Guid.NewGuid():N}.xml");
        var custom = IsDefaultInstance(lockPath) ? null : Path.GetFullPath(lockPath);
        return new AutostartRequest(host, CurrentUserSid() ?? string.Empty, DateTime.Now, Environment.GetEnvironmentVariable("PATH") ?? string.Empty, temporary, bot, supervisor, custom);
    }

    public static bool ManagedByAutostart(AutostartStatus status, string lockPath) {
        return status.Installed && IsDefaultInstance(lockPath);
    }

    private static bool IsDefaultInstance(string lockPath) {
        return PathsEqual(Path.GetFullPath(lockPath), SingleInstanceLock.ResolvePath(null));
    }

    public static Task<ServiceStepOutcome> ExecuteAsync(ServiceStep step) {
        return ExecuteAsync(step, SystemCommands.Instance);
    }

    public static async Task<ServiceStepOutcome> ExecuteAsync(ServiceStep step, ISystemCommands commands, CancellationToken cancellationToken = default) {
        switch(step) {
            case RunServiceStep run:
                var result = await commands.RunAsync(run.FileName, run.Arguments, cancellationToken);
                return result.ExitCode == 0 || run.AllowFailure
                    ? ServiceStepOutcome.Done
                    : ServiceStepOutcome.Failed($"Falló (código {result.ExitCode}): {result.Output.Trim()}");
            case StopProcessStep stop:
                return StopProcess(stop.ProcessId, stop.EntireTree);
            case StartDetachedStep start:
                return StartDetached(start);
            case WriteFileStep write:
                return WriteFile(write);
            case DeleteFileStep delete:
                return DeleteFile(delete.FilePath);
            default:
                return ServiceStepOutcome.Failed(null);
        }
    }

    public static string? CurrentUserSid() {
        return OperatingSystem.IsWindows() ? System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value : null;
    }

    private static bool PathsEqual(string first, string second) {
        return string.Equals(first, second, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string XdgConfigHome(string home) {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".config");
    }

    private static ServiceStepOutcome StartDetached(StartDetachedStep start) {
        try {
            using var process = Process.Start(new ProcessStartInfo(start.FileName, start.Arguments) { UseShellExecute = false, CreateNoWindow = true });
            return process != null ? ServiceStepOutcome.Done : ServiceStepOutcome.Failed(null);
        } catch(Win32Exception ex) {
            return ServiceStepOutcome.Failed($"No pude arrancarlo: {ex.Message}");
        }
    }

    private static ServiceStepOutcome WriteFile(WriteFileStep write) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(write.FilePath))!);
            var encoding = write.WindowsTaskEncoding ? AutostartDefinitions.WindowsTaskEncoding : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            File.WriteAllText(write.FilePath, write.Content, encoding);
            return ServiceStepOutcome.Done;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return ServiceStepOutcome.Failed($"No pude escribir {write.FilePath}: {ex.Message}");
        }
    }

    private static ServiceStepOutcome DeleteFile(string path) {
        try {
            File.Delete(path);
            return ServiceStepOutcome.Done;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return ServiceStepOutcome.Failed($"No pude borrar {path}: {ex.Message}");
        }
    }

    private static ServiceStepOutcome StopProcess(int processId, bool entireTree) {
        Process process;
        try {
            process = Process.GetProcessById(processId);
        } catch(ArgumentException) {
            return ServiceStepOutcome.Done;
        }

        using(process) {
            try {
                process.Kill(entireTree);
            } catch(InvalidOperationException) {
                return ServiceStepOutcome.Done;
            } catch(Win32Exception ex) {
                return ServiceStepOutcome.Failed($"No pude terminarlo: {ex.Message}");
            }

            if(!process.WaitForExit(_exitWait)) {
                return ServiceStepOutcome.Failed($"Sigue corriendo después de {_exitWait.TotalSeconds} s.");
            }
        }

        return ServiceStepOutcome.Done;
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}