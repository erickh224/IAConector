namespace IAConector.Application.Services.Hosting;

public sealed record AutostartCliContext(AutostartRequest Request, ISystemCommands Commands, Func<ServiceStep, Task<ServiceStepOutcome>> Execute);

public static class AutostartCli {

    public const string Name = "autostart";
    public const string Usage = "Uso: iaconector autostart on|off|status [--dry-run]";

    private const string _on = "on";
    private const string _off = "off";
    private const string _status = "status";
    private const string _dryRun = "--dry-run";
    private const int _usageExitCode = 2;

    public static async Task<int> RunAsync(IReadOnlyList<string> args, AutostartCliContext context, TextWriter output) {
        var verb = args.Count > 1 ? args[1].ToLowerInvariant() : string.Empty;
        var dryRun = args.Skip(2).Any(a => string.Equals(a, _dryRun, StringComparison.OrdinalIgnoreCase));
        var unknown = args.Skip(2).FirstOrDefault(a => !string.Equals(a, _dryRun, StringComparison.OrdinalIgnoreCase));
        if(verb is not (_on or _off or _status) || unknown != null) {
            await output.WriteLineAsync(Usage);
            return _usageExitCode;
        }

        var host = context.Request.Host;
        var status = await AutostartStatusReader.ReadAsync(host, context.Commands);
        if(verb == _status) {
            await PrintStatusAsync(output, host.Platform, status, context.Request.SupervisorProcessId);
            return 0;
        }

        var action = verb == _on ? AutostartAction.On : AutostartAction.Off;
        if(CustomDataRefusal(context.Request) is { } refusal) {
            await output.WriteLineAsync(refusal);
            return 1;
        }

        if(action == AutostartAction.On && !IsBotExecutable(host.ExecutablePath)) {
            await output.WriteLineAsync($"No puedo activarlo desde {host.ExecutablePath}: corre el iaconector instalado («iaconector autostart on»).");
            return 1;
        }

        if(action == AutostartAction.Off && !status.Installed) {
            await output.WriteLineAsync("El arranque automático no está activado: no hay nada que apagar.");
            return 0;
        }

        foreach(var step in AutostartPlanner.Plan(action, context.Request)) {
            await output.WriteLineAsync(ServiceStepText.Line(step, dryRun));
            if(dryRun) {
                foreach(var line in ServiceStepText.ContentLines(step)) {
                    await output.WriteLineAsync(line);
                }

                continue;
            }

            var outcome = await context.Execute(step);
            if(!outcome.Succeeded) {
                if(outcome.Problem != null) {
                    await output.WriteLineAsync($"  {outcome.Problem}");
                }

                return 1;
            }
        }

        if(!dryRun) {
            await output.WriteLineAsync(action == AutostartAction.On ? OnNote(host.Platform) : OffNote(context.Request.BotProcessId != null));
        }

        return 0;
    }

    public static string ManagerName(UserConfigPlatform platform) {
        return platform switch {
            UserConfigPlatform.Windows => $"tarea {AutostartNames.WindowsTask} del Programador de tareas",
            UserConfigPlatform.MacOS => $"agente {AutostartNames.LaunchdLabel} de launchd",
            _ => $"unidad {AutostartNames.SystemdUnit} de systemd --user"
        };
    }

    public static string StatusText(UserConfigPlatform platform, AutostartStatus status) {
        if(!status.Installed) {
            return "apagado (actívalo con «iaconector autostart on»)";
        }

        if(!status.Paused) {
            return $"activado ({ManagerName(platform)})";
        }

        return platform == UserConfigPlatform.Windows
            ? $"en pausa: «iaconector stop» desactivó la {ManagerName(platform)}; vuelve con «iaconector restart»"
            : $"en pausa: el bot está detenido; vuelve con «iaconector restart» o al iniciar sesión otra vez ({ManagerName(platform)})";
    }

    public static string? CustomDataRefusal(AutostartRequest request) {
        return request.CustomInstanceLock is { } custom
            ? $"Este bot usa otra carpeta de datos (candado {custom}). El arranque automático es uno solo y maneja el bot de la carpeta por defecto: quita Bot:InstanceLockPath para activarlo o apagarlo."
            : null;
    }

    public static bool IsBotExecutable(string path) {
        return string.Equals(Path.GetFileNameWithoutExtension(path), BotServiceControl.BotProcessName, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task PrintStatusAsync(TextWriter output, UserConfigPlatform platform, AutostartStatus status, int? supervisorProcessId) {
        await output.WriteLineAsync($"Arranque automático: {StatusText(platform, status)}");
        if(status.Outdated) {
            await output.WriteLineAsync("  La tarea es de una versión anterior y no usa el supervisor: actualízala con «iaconector autostart on».");
        }

        await output.WriteLineAsync($"Supervisor: {SupervisorText(supervisorProcessId)}");
    }

    public static string SupervisorText(int? supervisorProcessId) {
        return supervisorProcessId is { } pid ? $"corriendo (PID {pid})" : "no está corriendo";
    }

    private static string OnNote(UserConfigPlatform platform) {
        return platform switch {
            UserConfigPlatform.Windows => "Listo: arranque automático activado. Si el bot se cae, el supervisor lo vuelve a levantar en segundos; la tarea lo arranca al iniciar sesión y revisa cada 15 min.",
            UserConfigPlatform.MacOS => "Listo: arranque automático activado. launchd lo arranca al iniciar sesión y lo vuelve a levantar si se cae.",
            _ => "Listo: arranque automático activado. systemd lo arranca al iniciar sesión y lo vuelve a levantar si se cae. Para que siga corriendo sin una sesión abierta: loginctl enable-linger $USER"
        };
    }

    private static string OffNote(bool botWasRunning) {
        return botWasRunning
            ? "Listo: arranque automático apagado. El bot sigue corriendo, pero ya no vuelve solo; detenlo con «iaconector stop»."
            : "Listo: arranque automático apagado.";
    }
}