using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

/// <summary>
/// <c>iaconector status</c>, <c>restart</c> y <c>stop</c>: el estado del bot (versión, si corre, el arranque automático
/// y el final del log) y reiniciarlo o detenerlo con el mismo gestor que instaló el instalador. El plan sale de
/// <see cref="ServiceControlPlanner"/>; con <c>--dry-run</c> solo se muestra.
/// </summary>
internal static class ServiceCommand {

    public const string Status = "status";
    public const string Restart = "restart";
    public const string Stop = "stop";

    private const int LogLines = 15;
    private const string BotProcessName = "IAConector.Api";
    private const string CommandName = "iaconector";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(15);

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        var userConfigPath = UserConfigFile.ResolvePath();
        var configuration = CliConfiguration.Load(userConfigPath);
        var instance = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        var host = CurrentHost();
        var held = FindRunningBot(SingleInstanceLock.ResolvePath(instance.InstanceLockPath), out var running);
        var autostart = await IsAutostartInstalledAsync(host);

        if(string.Equals(args[0], Status, StringComparison.OrdinalIgnoreCase)) {
            PrintStatus(userConfigPath, held, running, autostart);
            return 0;
        }

        var action = string.Equals(args[0], Stop, StringComparison.OrdinalIgnoreCase) ? ServiceAction.Stop : ServiceAction.Restart;
        var steps = ServiceControlPlanner.Plan(action, host, autostart, running);
        var dryRun = args.Skip(1).Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));
        if(steps.Count == 0) {
            Console.WriteLine(held
                ? "El bot está corriendo, pero no pude ver su PID: detenlo desde la terminal en que lo abriste."
                : "El bot no está corriendo y no hay arranque automático instalado: no hay nada que detener.");
            return held ? 1 : 0;
        }

        foreach(var step in steps) {
            Console.WriteLine($"{(dryRun ? "[dry-run] " : string.Empty)}{step.Description}{Describe(step)}");
            if(!dryRun && !await ExecuteAsync(step)) {
                return 1;
            }
        }

        if(!dryRun) {
            Console.WriteLine(action == ServiceAction.Stop
                ? StopNote(host.Platform, autostart)
                : $"Listo. El log sigue en {AppLogFile.Latest(AppLogFile.DefaultPath()) ?? AppLogFile.DefaultPath()}");
        }

        return 0;
    }

    private static string StopNote(UserConfigPlatform platform, bool autostart) {
        if(!autostart) {
            return "Listo: el bot quedó detenido. Arráncalo con «iaconector» o «iaconector restart».";
        }

        return platform == UserConfigPlatform.Windows
            ? "Listo: el bot quedó detenido y la tarea desactivada. Vuelve con «iaconector restart»."
            : "Listo: el bot quedó detenido hasta «iaconector restart» o hasta que vuelvas a iniciar sesión.";
    }

    private static string Describe(ServiceStep step) {
        return step switch {
            RunServiceStep run => $": {run.FileName} {string.Join(' ', run.Arguments)}",
            StartDetachedStep start => $": {start.FileName} {string.Join(' ', start.Arguments)}",
            _ => string.Empty
        };
    }

    private static ServiceHost CurrentHost() {
        var platform = UserConfigFile.CurrentPlatform;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var definition = platform switch {
            UserConfigPlatform.Windows => string.Empty,
            UserConfigPlatform.MacOS => Path.Combine(home, "Library", "LaunchAgents", $"{AutostartNames.LaunchdLabel}.plist"),
            _ => Path.Combine(XdgConfigHome(home), "systemd", "user", AutostartNames.SystemdUnit)
        };
        return new ServiceHost(platform, Environment.SystemDirectory, Environment.ProcessPath ?? BotProcessName, definition, platform == UserConfigPlatform.MacOS ? GetEffectiveUserId() : 0);
    }

    private static string XdgConfigHome(string home) {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".config");
    }

    /// <summary>
    /// Si un bot tiene el candado y, si se puede saber, su PID. En macOS y Linux el candado no deja leerlo: se busca el
    /// proceso por su nombre, que es el del enlace «iaconector» si se lanzó con el comando.
    /// </summary>
    private static bool FindRunningBot(string lockPath, out int? processId) {
        processId = null;
        if(!SingleInstanceLock.IsHeld(lockPath, out var owner)) {
            return false;
        }

        if(owner != null) {
            processId = owner;
            return true;
        }

        var candidates = new[] { BotProcessName, CommandName }
            .SelectMany(Process.GetProcessesByName)
            .Select(p => {
                using(p) {
                    return p.Id;
                }
            })
            .Where(id => id != Environment.ProcessId)
            .Distinct()
            .ToList();
        processId = candidates.Count == 1 ? candidates[0] : null;
        return true;
    }

    private static async Task<bool> IsAutostartInstalledAsync(ServiceHost host) {
        if(host.Platform != UserConfigPlatform.Windows) {
            return File.Exists(host.AutostartDefinitionPath);
        }

        var result = await RunProcessAsync(Path.Combine(host.SystemDirectory, "schtasks.exe"), ["/Query", "/TN", AutostartNames.WindowsTask]);
        return result.ExitCode == 0;
    }

    private static void PrintStatus(string userConfigPath, bool held, int? running, bool autostart) {
        Console.WriteLine(AppVersion.Banner);
        Console.WriteLine($"Bot: {(running is { } pid ? $"corriendo (PID {pid})" : held ? "corriendo (no pude ver su PID)" : "no está corriendo")}");
        Console.WriteLine($"Arranque automático: {(autostart ? "instalado" : "no instalado (instálalo con el instalador y -Autostart / --autostart)")}");
        Console.WriteLine($"Configuración: {userConfigPath}{(File.Exists(userConfigPath) ? string.Empty : " (no existe: corre «iaconector setup»)")}");
        var log = AppLogFile.Latest(AppLogFile.DefaultPath());
        if(log == null) {
            Console.WriteLine($"Log: {AppLogFile.DefaultPath()} (todavía vacío)");
            return;
        }

        Console.WriteLine($"Log: {log}");
        Console.WriteLine();
        try {
            foreach(var line in AppLogFile.Tail(log, LogLines)) {
                Console.WriteLine($"  {line}");
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Console.WriteLine($"  (no pude leerlo: {ex.Message})");
        }
    }

    private static async Task<bool> ExecuteAsync(ServiceStep step) {
        switch(step) {
            case RunServiceStep run:
                var result = await RunProcessAsync(run.FileName, run.Arguments);
                if(result.ExitCode == 0 || run.AllowFailure) {
                    return true;
                }

                Console.WriteLine($"  Falló (código {result.ExitCode}): {result.Output.Trim()}");
                return false;
            case StopProcessStep stop:
                return StopProcess(stop.ProcessId);
            case StartDetachedStep start:
                try {
                    using var process = Process.Start(new ProcessStartInfo(start.FileName, start.Arguments) { UseShellExecute = false, CreateNoWindow = true });
                    return process != null;
                } catch(Win32Exception ex) {
                    Console.WriteLine($"  No pude arrancarlo: {ex.Message}");
                    return false;
                }
            default:
                return false;
        }
    }

    private static bool StopProcess(int processId) {
        Process process;
        try {
            process = Process.GetProcessById(processId);
        } catch(ArgumentException) {
            return true;
        }

        using(process) {
            try {
                process.Kill(entireProcessTree: true);
            } catch(InvalidOperationException) {
                return true;
            } catch(Win32Exception ex) {
                Console.WriteLine($"  No pude terminarlo: {ex.Message}");
                return false;
            }

            if(!process.WaitForExit(ExitWait)) {
                Console.WriteLine($"  Sigue corriendo después de {ExitWait.TotalSeconds} s.");
                return false;
            }
        }

        return true;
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

            using var timeout = new CancellationTokenSource(CommandTimeout);
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, (await stdout) + (await stderr));
        } catch(Win32Exception ex) {
            return (-1, $"No pude ejecutar {fileName}: {ex.Message}");
        } catch(OperationCanceledException) {
            return (-1, $"{fileName} no terminó en {CommandTimeout.TotalSeconds} s.");
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}
