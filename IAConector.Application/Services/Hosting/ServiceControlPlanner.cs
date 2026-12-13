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

public sealed record StopProcessStep(string Description, int ProcessId, bool EntireTree = true) : ServiceStep(Description);

public sealed record StartDetachedStep(string Description, string FileName, IReadOnlyList<string> Arguments) : ServiceStep(Description);

public sealed record WriteFileStep(string Description, string FilePath, string Content, bool WindowsTaskEncoding = false) : ServiceStep(Description);

public sealed record DeleteFileStep(string Description, string FilePath) : ServiceStep(Description);

public sealed record ServiceHost(UserConfigPlatform Platform, string SystemDirectory, string ExecutablePath, string AutostartDefinitionPath, uint UserId = 0);

public static class ServiceControlPlanner {

    public static IReadOnlyList<ServiceStep> Plan(ServiceAction action, ServiceHost host, bool autostartInstalled, int? runningProcessId, int? supervisorProcessId = null) {
        var steps = new List<ServiceStep>();
        var running = new RunningProcesses(runningProcessId, supervisorProcessId);
        if(!autostartInstalled) {
            AddStopRunning(steps, running);
            if(action == ServiceAction.Restart) {
                steps.Add(supervisorProcessId == null ? StartDetached(host) : StartDetachedSupervisor(host));
            }

            return steps;
        }

        switch(host.Platform) {
            case UserConfigPlatform.Windows:
                PlanWindows(steps, action, host, running);
                break;
            case UserConfigPlatform.MacOS:
                PlanLaunchd(steps, action, host, running);
                break;
            default:
                PlanSystemd(steps, action, running);
                break;
        }

        return steps;
    }

    public static IReadOnlyList<ServiceStep> PlanResume(BotRunMode mode, ServiceHost host) {
        return mode switch {
            BotRunMode.Autostart => ResumeAutostart(host),
            BotRunMode.Supervisor => [StartDetachedSupervisor(host)],
            BotRunMode.Bot => [StartDetached(host)],
            _ => []
        };
    }

    public static StartDetachedStep StartDetached(ServiceHost host) {
        return host.Platform == UserConfigPlatform.Windows
            ? new StartDetachedStep("Arranco el bot en segundo plano, sin ventana", Path.Combine(host.SystemDirectory, "conhost.exe"), ["--headless", host.ExecutablePath])
            : new StartDetachedStep("Arranco el bot en segundo plano", "/bin/sh", ["-c", "nohup \"$0\" >/dev/null 2>&1 &", host.ExecutablePath]);
    }

    private static StartDetachedStep StartDetachedSupervisor(ServiceHost host) {
        string[] supervised = [AutostartDefinitions.RunCommand, AutostartDefinitions.SupervisedFlag];
        return host.Platform == UserConfigPlatform.Windows
            ? new StartDetachedStep("Arranco el supervisor del bot en segundo plano, sin ventana", Path.Combine(host.SystemDirectory, "conhost.exe"), ["--headless", host.ExecutablePath, .. supervised])
            : new StartDetachedStep("Arranco el supervisor del bot en segundo plano", "/bin/sh", ["-c", "nohup \"$0\" \"$@\" >/dev/null 2>&1 &", host.ExecutablePath, .. supervised]);
    }

    private static IReadOnlyList<ServiceStep> ResumeAutostart(ServiceHost host) {
        switch(host.Platform) {
            case UserConfigPlatform.Windows:
                var schtasks = Path.Combine(host.SystemDirectory, "schtasks.exe");
                return [
                    new RunServiceStep($"Activo la tarea {AutostartNames.WindowsTask}", schtasks, ["/Change", "/TN", AutostartNames.WindowsTask, "/ENABLE"]),
                    new RunServiceStep($"Arranco la tarea {AutostartNames.WindowsTask}", schtasks, ["/Run", "/TN", AutostartNames.WindowsTask])
                ];
            case UserConfigPlatform.MacOS:
                var domain = $"gui/{host.UserId}";
                return [
                    new RunServiceStep($"Cargo el agente {AutostartNames.LaunchdLabel} si estaba detenido", "/bin/launchctl", ["bootstrap", domain, host.AutostartDefinitionPath], AllowFailure: true),
                    new RunServiceStep($"Reinicio el agente {AutostartNames.LaunchdLabel}", "/bin/launchctl", ["kickstart", "-k", $"{domain}/{AutostartNames.LaunchdLabel}"])
                ];
            default:
                return [new RunServiceStep($"Reinicio {AutostartNames.SystemdUnit}", "systemctl", ["--user", "restart", AutostartNames.SystemdUnit])];
        }
    }

    private static void PlanWindows(List<ServiceStep> steps, ServiceAction action, ServiceHost host, RunningProcesses running) {
        var schtasks = Path.Combine(host.SystemDirectory, "schtasks.exe");
        steps.Add(new RunServiceStep($"Termino la tarea {AutostartNames.WindowsTask} si está corriendo", schtasks, ["/End", "/TN", AutostartNames.WindowsTask], AllowFailure: true));
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Desactivo la tarea {AutostartNames.WindowsTask} para que no lo vuelva a levantar", schtasks, ["/Change", "/TN", AutostartNames.WindowsTask, "/DISABLE"]));
            AddStopRunning(steps, running);
            return;
        }

        steps.Add(new RunServiceStep($"Activo la tarea {AutostartNames.WindowsTask}", schtasks, ["/Change", "/TN", AutostartNames.WindowsTask, "/ENABLE"]));
        AddStopRunning(steps, running);
        steps.Add(new RunServiceStep($"Arranco la tarea {AutostartNames.WindowsTask}", schtasks, ["/Run", "/TN", AutostartNames.WindowsTask]));
    }

    private static void PlanLaunchd(List<ServiceStep> steps, ServiceAction action, ServiceHost host, RunningProcesses running) {
        var domain = $"gui/{host.UserId}";
        var service = $"{domain}/{AutostartNames.LaunchdLabel}";
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Descargo el agente {AutostartNames.LaunchdLabel} de launchd", "/bin/launchctl", ["bootout", service], AllowFailure: true));
            AddStopRunning(steps, running);
            return;
        }

        AddStopRunning(steps, running);
        steps.Add(new RunServiceStep($"Cargo el agente {AutostartNames.LaunchdLabel} si estaba detenido", "/bin/launchctl", ["bootstrap", domain, host.AutostartDefinitionPath], AllowFailure: true));
        steps.Add(new RunServiceStep($"Reinicio el agente {AutostartNames.LaunchdLabel}", "/bin/launchctl", ["kickstart", "-k", service]));
    }

    private static void PlanSystemd(List<ServiceStep> steps, ServiceAction action, RunningProcesses running) {
        if(action == ServiceAction.Stop) {
            steps.Add(new RunServiceStep($"Detengo {AutostartNames.SystemdUnit}", "systemctl", ["--user", "stop", AutostartNames.SystemdUnit]));
            AddStopRunning(steps, running);
            return;
        }

        AddStopRunning(steps, running);
        steps.Add(new RunServiceStep($"Reinicio {AutostartNames.SystemdUnit}", "systemctl", ["--user", "restart", AutostartNames.SystemdUnit]));
    }

    private static void AddStopRunning(List<ServiceStep> steps, RunningProcesses running) {
        if(running.SupervisorProcessId is { } supervisor) {
            steps.Add(new StopProcessStep($"Termino el supervisor (PID {supervisor}) para que no vuelva a levantar el bot", supervisor));
        }

        if(running.BotProcessId is { } pid && pid != running.SupervisorProcessId) {
            steps.Add(new StopProcessStep($"Termino el bot que está corriendo (PID {pid})", pid));
        }
    }

    private sealed record RunningProcesses(int? BotProcessId, int? SupervisorProcessId);
}