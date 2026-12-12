namespace IAConector.Application.Services.Hosting;

public enum ServiceAction {
    Restart,
    Stop
}

/// <summary>Los nombres con que el instalador registra el arranque automático en cada sistema.</summary>
public static class AutostartNames {
    public const string WindowsTask = "IAConector-app";
    public const string LaunchdLabel = "com.iaconector.agent";
    public const string SystemdUnit = "iaconector.service";
}

public abstract record ServiceStep(string Description);

/// <param name="AllowFailure">Un código distinto de 0 no corta el plan (por ejemplo, cargar un agente que ya estaba cargado).</param>
public sealed record RunServiceStep(string Description, string FileName, IReadOnlyList<string> Arguments, bool AllowFailure = false) : ServiceStep(Description);

/// <summary>Termina el bot que tiene el candado, con lo que haya lanzado (Claude Code en modo agente, servidores MCP locales).</summary>
public sealed record StopProcessStep(string Description, int ProcessId) : ServiceStep(Description);

/// <summary>Lanza el bot en segundo plano, sin ventana y sin atarlo a la terminal: sin arranque automático no hay quién lo levante.</summary>
public sealed record StartDetachedStep(string Description, string FileName, IReadOnlyList<string> Arguments) : ServiceStep(Description);

/// <param name="UserId">El uid del usuario en macOS: el dominio de launchd es gui/&lt;uid&gt;.</param>
public sealed record ServiceHost(UserConfigPlatform Platform, string SystemDirectory, string ExecutablePath, string AutostartDefinitionPath, uint UserId = 0);

/// <summary>
/// Qué hacen <c>iaconector restart</c> e <c>iaconector stop</c> en cada sistema, sin ejecutar nada. Con el arranque
/// automático del instalador se usa su gestor (Programador de tareas, launchd o systemd) para que la próxima caída lo
/// siga levantando; sin él, se termina el bot del candado y, al reiniciar, se lanza de nuevo en segundo plano.
/// stop en Windows desactiva la tarea (si no, la volvería a levantar en 15 min) y restart la reactiva; en macOS y Linux
/// el bot detenido vuelve al iniciar sesión. restart termina antes el bot del candado aunque no lo haya lanzado el
/// gestor (uno abierto a mano en una terminal): si no, seguiría corriendo y el que levanta el gestor saldría sin
/// arrancar por el candado.
/// </summary>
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
