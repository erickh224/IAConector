using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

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

    private static readonly TimeSpan _commandTimeout = TimeSpan.FromSeconds(30);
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

        var candidates = Process.GetProcessesByName(BotProcessName)
            .Select(p => {
                using(p) {
                    return p.Id;
                }
            })
            .Where(id => id != Environment.ProcessId)
            .Distinct()
            .ToList();
        return new RunningBot(true, candidates.Count == 1 ? candidates[0] : null);
    }

    public static async Task<bool> IsAutostartInstalledAsync(ServiceHost host) {
        if(host.Platform != UserConfigPlatform.Windows) {
            return File.Exists(host.AutostartDefinitionPath);
        }

        var result = await RunProcessAsync(Path.Combine(host.SystemDirectory, "schtasks.exe"), ["/Query", "/TN", AutostartNames.WindowsTask]);
        return result.ExitCode == 0;
    }

    public static async Task<ServiceStepOutcome> ExecuteAsync(ServiceStep step) {
        switch(step) {
            case RunServiceStep run:
                var result = await RunProcessAsync(run.FileName, run.Arguments);
                return result.ExitCode == 0 || run.AllowFailure
                    ? ServiceStepOutcome.Done
                    : ServiceStepOutcome.Failed($"Falló (código {result.ExitCode}): {result.Output.Trim()}");
            case StopProcessStep stop:
                return StopProcess(stop.ProcessId);
            case StartDetachedStep start:
                try {
                    using var process = Process.Start(new ProcessStartInfo(start.FileName, start.Arguments) { UseShellExecute = false, CreateNoWindow = true });
                    return process != null ? ServiceStepOutcome.Done : ServiceStepOutcome.Failed(null);
                } catch(Win32Exception ex) {
                    return ServiceStepOutcome.Failed($"No pude arrancarlo: {ex.Message}");
                }
            default:
                return ServiceStepOutcome.Failed(null);
        }
    }

    private static string XdgConfigHome(string home) {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".config");
    }

    private static ServiceStepOutcome StopProcess(int processId) {
        Process process;
        try {
            process = Process.GetProcessById(processId);
        } catch(ArgumentException) {
            return ServiceStepOutcome.Done;
        }

        using(process) {
            try {
                process.Kill(entireProcessTree: true);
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

    private static async Task<(int ExitCode, string Output)> RunProcessAsync(string fileName, IReadOnlyList<string> arguments) {
        var info = new ProcessStartInfo(fileName, arguments) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        try {
            using var process = Process.Start(info);
            if(process == null) {
                return (-1, $"No pude ejecutar {fileName}.");
            }

            using var timeout = new CancellationTokenSource(_commandTimeout);
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, (await stdout) + (await stderr));
        } catch(Win32Exception ex) {
            return (-1, $"No pude ejecutar {fileName}: {ex.Message}");
        } catch(OperationCanceledException) {
            return (-1, $"{fileName} no terminó en {_commandTimeout.TotalSeconds} s.");
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}
