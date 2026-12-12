namespace IAConector.Application.Services.Hosting;

public enum ServiceAction {
    Restart,
    Stop
}

public static class AutostartNames {
    public const string WindowsTask = "IAConector-app";
    public const string LaunchdLabel = "com.iaconector.agent";
    public const string SystemdUnit = "iaconector.service";
}

public abstract record ServiceStep(string Description);

public sealed record RunServiceStep(string Description, string FileName, IReadOnlyList<string> Arguments, bool AllowFailure = false) : ServiceStep(Description);

public sealed record StopProcessStep(string Description, int ProcessId) : ServiceStep(Description);

public sealed record StartDetachedStep(string Description, string FileName, IReadOnlyList<string> Arguments) : ServiceStep(Description);

public sealed record ServiceHost(UserConfigPlatform Platform, string SystemDirectory, string ExecutablePath, string AutostartDefinitionPath, uint UserId = 0);

public static class ServiceControlPlanner {

    public static IReadOnlyList<ServiceStep> Plan(ServiceAction action, ServiceHost host, bool autostartInstalled, int? runningProcessId) {
        var steps = new List<ServiceStep>();
        if(!autostartInstalled) {
            AddStopRunning(steps, runningProcessId);
            if(action == ServiceAction.Restart) {
                steps.Add(StartDetached(host));
            }

            return steps;
        }

        switch(host.Platform) {
            case UserConfigPlatform.Windows:
                PlanWindows(steps, action, host, runningProcessId);
                break;
            case UserConfigPlatform.MacOS:
                PlanLaunchd(steps, action, host, runningProcessId);
                break;
            default:
                PlanSystemd(steps, action, runningProcessId);
                break;
        }

        return steps;
    }

    private static void PlanWindows(List<ServiceStep> steps, ServiceAction action, ServiceHost host, int? runningProcessId) {
        var schtasks = Path.Combine(host.SystemDirectory, "schtasks.exe");
        steps.Add(new RunServiceStep($"Termino la tarea {AutostartNames.WindowsTask} si está corriendo", schtasks, ["/End", "/TN", AutostartNames.WindowsTask], AllowFailure: true));
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Desactivo la tarea {AutostartNames.WindowsTask} para que no lo vuelva a levantar", schtasks, ["/Change", "/TN", AutostartNames.WindowsTask, "/DISABLE"]));
            AddStopRunning(steps, runningProcessId);
            return;
        }

        steps.Add(new RunServiceStep($"Activo la tarea {AutostartNames.WindowsTask}", schtasks, ["/Change", "/TN", AutostartNames.WindowsTask, "/ENABLE"]));
        AddStopRunning(steps, runningProcessId);
        steps.Add(new RunServiceStep($"Arranco la tarea {AutostartNames.WindowsTask}", schtasks, ["/Run", "/TN", AutostartNames.WindowsTask]));
    }

    private static void PlanLaunchd(List<ServiceStep> steps, ServiceAction action, ServiceHost host, int? runningProcessId) {
        var domain = $"gui/{host.UserId}";
        var service = $"{domain}/{AutostartNames.LaunchdLabel}";
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Descargo el agente {AutostartNames.LaunchdLabel} de launchd", "/bin/launchctl", ["bootout", service], AllowFailure: true));
            AddStopRunning(steps, runningProcessId);
            return;
        }

        AddStopRunning(steps, runningProcessId);
        steps.Add(new RunServiceStep($"Cargo el agente {AutostartNames.LaunchdLabel} si estaba detenido", "/bin/launchctl", ["bootstrap", domain, host.AutostartDefinitionPath], AllowFailure: true));
        steps.Add(new RunServiceStep($"Reinicio el agente {AutostartNames.LaunchdLabel}", "/bin/launchctl", ["kickstart", "-k", service]));
    }

    private static void PlanSystemd(List<ServiceStep> steps, ServiceAction action, int? runningProcessId) {
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Detengo {AutostartNames.SystemdUnit}", "systemctl", ["--user", "stop", AutostartNames.SystemdUnit]));
            AddStopRunning(steps, runningProcessId);
            return;
        }

        AddStopRunning(steps, runningProcessId);
        steps.Add(new RunServiceStep($"Reinicio {AutostartNames.SystemdUnit}", "systemctl", ["--user", "restart", AutostartNames.SystemdUnit]));
    }

    private static void AddStopRunning(List<ServiceStep> steps, int? runningProcessId) {
        if(runningProcessId is { } pid) {
            steps.Add(new StopProcessStep($"Termino el bot que está corriendo (PID {pid})", pid));
        }
    }

    private static StartDetachedStep StartDetached(ServiceHost host) {
        return host.Platform == UserConfigPlatform.Windows
            ? new StartDetachedStep("Arranco el bot en segundo plano, sin ventana", Path.Combine(host.SystemDirectory, "conhost.exe"), ["--headless", host.ExecutablePath])
            : new StartDetachedStep("Arranco el bot en segundo plano", "/bin/sh", ["-c", "nohup \"$0\" >/dev/null 2>&1 &", host.ExecutablePath]);
    }
}
