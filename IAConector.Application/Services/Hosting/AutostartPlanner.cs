namespace IAConector.Application.Services.Hosting;

public enum AutostartAction {
    On,
    Off
}

public sealed record AutostartRequest(ServiceHost Host, string UserSid, DateTime Now, string PathVariable, string TemporaryFile, int? BotProcessId = null, int? SupervisorProcessId = null, string? CustomInstanceLock = null);

public static class AutostartPlanner {

    private const string _launchctl = "/bin/launchctl";
    private const string _systemctl = "systemctl";

    public static IReadOnlyList<ServiceStep> Plan(AutostartAction action, AutostartRequest request) {
        return request.Host.Platform switch {
            UserConfigPlatform.Windows => action == AutostartAction.On ? WindowsOn(request) : WindowsOff(request),
            UserConfigPlatform.MacOS => action == AutostartAction.On ? LaunchdOn(request) : LaunchdOff(request),
            _ => action == AutostartAction.On ? SystemdOn(request) : SystemdOff(request)
        };
    }

    public static string DefinitionText(AutostartRequest request) {
        var host = request.Host;
        return host.Platform switch {
            UserConfigPlatform.Windows => AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(host.ExecutablePath, host.SystemDirectory, request.UserSid, request.Now)),
            UserConfigPlatform.MacOS => AutostartDefinitions.LaunchdPlist(new UnixAgentDefinition(host.ExecutablePath, request.PathVariable)),
            _ => AutostartDefinitions.SystemdUnit(new UnixAgentDefinition(host.ExecutablePath, request.PathVariable))
        };
    }

    private static IReadOnlyList<ServiceStep> WindowsOn(AutostartRequest request) {
        var schtasks = Schtasks(request.Host);
        var task = AutostartNames.WindowsTask;
        return [
            new WriteFileStep($"Escribo la definición de la tarea {task}", request.TemporaryFile, DefinitionText(request), WindowsTaskEncoding: true),
            new RunServiceStep($"Registro la tarea {task} (si ya estaba, la reemplazo)", schtasks, ["/Create", "/TN", task, "/XML", request.TemporaryFile, "/F"]),
            new DeleteFileStep("Borro la definición temporal", request.TemporaryFile),
            new RunServiceStep($"Arranco la tarea {task}", schtasks, ["/Run", "/TN", task])
        ];
    }

    private static IReadOnlyList<ServiceStep> WindowsOff(AutostartRequest request) {
        var task = AutostartNames.WindowsTask;
        var steps = new List<ServiceStep> {
            new RunServiceStep($"Borro la tarea {task}", Schtasks(request.Host), ["/Delete", "/TN", task, "/F"])
        };
        if(request.SupervisorProcessId is { } supervisor) {
            steps.Add(new StopProcessStep($"Termino el supervisor (PID {supervisor}); el bot sigue corriendo", supervisor, EntireTree: false));
        }

        return steps;
    }

    private static IReadOnlyList<ServiceStep> LaunchdOn(AutostartRequest request) {
        var host = request.Host;
        var domain = $"gui/{host.UserId}";
        return [
            new WriteFileStep($"Escribo el agente {AutostartNames.LaunchdLabel}", host.AutostartDefinitionPath, DefinitionText(request)),
            new RunServiceStep("Descargo la versión anterior del agente si estaba cargada", _launchctl, ["bootout", $"{domain}/{AutostartNames.LaunchdLabel}"], AllowFailure: true),
            new RunServiceStep($"Cargo el agente {AutostartNames.LaunchdLabel} en launchd", _launchctl, ["bootstrap", domain, host.AutostartDefinitionPath])
        ];
    }

    private static IReadOnlyList<ServiceStep> LaunchdOff(AutostartRequest request) {
        var host = request.Host;
        var steps = new List<ServiceStep> {
            new RunServiceStep($"Descargo el agente {AutostartNames.LaunchdLabel} de launchd", _launchctl, ["bootout", $"gui/{host.UserId}/{AutostartNames.LaunchdLabel}"], AllowFailure: true),
            new DeleteFileStep($"Borro el agente {host.AutostartDefinitionPath}", host.AutostartDefinitionPath)
        };
        AddRelaunchWithoutManager(steps, request);
        return steps;
    }

    private static IReadOnlyList<ServiceStep> SystemdOn(AutostartRequest request) {
        var unit = AutostartNames.SystemdUnit;
        return [
            new WriteFileStep($"Escribo la unidad {unit}", request.Host.AutostartDefinitionPath, DefinitionText(request)),
            new RunServiceStep("Recargo las unidades de systemd", _systemctl, ["--user", "daemon-reload"]),
            new RunServiceStep($"Activo {unit} para que arranque al iniciar sesión", _systemctl, ["--user", "enable", unit]),
            new RunServiceStep($"Arranco {unit}", _systemctl, ["--user", "restart", unit])
        ];
    }

    private static IReadOnlyList<ServiceStep> SystemdOff(AutostartRequest request) {
        var unit = AutostartNames.SystemdUnit;
        var steps = new List<ServiceStep> {
            new RunServiceStep($"Desactivo y detengo {unit}", _systemctl, ["--user", "disable", "--now", unit], AllowFailure: true),
            new DeleteFileStep($"Borro la unidad {request.Host.AutostartDefinitionPath}", request.Host.AutostartDefinitionPath),
            new RunServiceStep("Recargo las unidades de systemd", _systemctl, ["--user", "daemon-reload"], AllowFailure: true)
        };
        AddRelaunchWithoutManager(steps, request);
        return steps;
    }

    private static void AddRelaunchWithoutManager(List<ServiceStep> steps, AutostartRequest request) {
        if(request.BotProcessId is not { } pid) {
            return;
        }

        steps.Add(new StopProcessStep($"Me aseguro de que el bot anterior (PID {pid}) terminó", pid));
        steps.Add(ServiceControlPlanner.StartDetached(request.Host) with { Description = "Lo vuelvo a arrancar en segundo plano, ahora sin arranque automático" });
    }

    private static string Schtasks(ServiceHost host) {
        return Path.Combine(host.SystemDirectory, "schtasks.exe");
    }
}