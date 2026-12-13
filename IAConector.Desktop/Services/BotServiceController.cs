using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services;

public sealed record BotProcessState(bool Running, int? ProcessId, int? SupervisorProcessId = null);

public sealed record ServiceRunResult(bool Succeeded, string Message);

public interface IBotServiceController {
    Task<BotProcessState> GetStateAsync(CancellationToken cancellationToken = default);

    Task<ServiceRunResult> RunAsync(ServiceAction action, CancellationToken cancellationToken = default);

    Task<AutostartStatus> GetAutostartAsync(CancellationToken cancellationToken = default);

    Task<ServiceRunResult> SetAutostartAsync(bool enabled, CancellationToken cancellationToken = default);

    Task<BotRunMode> GetRunModeAsync(CancellationToken cancellationToken = default);

    Task<ServiceRunResult> ResumeAsync(BotRunMode mode, CancellationToken cancellationToken = default);
}

internal sealed class BotServiceController : IBotServiceController {

    private readonly IBotEnvironment _environment;
    private readonly Func<string?> _findBotExecutable;

    public BotServiceController(IBotEnvironment environment) : this(environment, BotExecutable.Find) {
    }

    internal BotServiceController(IBotEnvironment environment, Func<string?> findBotExecutable) {
        _environment = environment;
        _findBotExecutable = findBotExecutable;
    }

    private string LockFile => _environment.Current.Locations.InstanceLockFile;

    public Task<BotProcessState> GetStateAsync(CancellationToken cancellationToken = default) {
        var bot = BotServiceControl.FindRunningBot(LockFile);
        var supervisor = BotServiceControl.FindRunningSupervisor(LockFile);
        return Task.FromResult(new BotProcessState(bot.Held, bot.ProcessId, supervisor.ProcessId));
    }

    public async Task<ServiceRunResult> RunAsync(ServiceAction action, CancellationToken cancellationToken = default) {
        var executable = _findBotExecutable();
        var host = BotServiceControl.CurrentHost(executable ?? BotServiceControl.BotProcessName);
        var bot = BotServiceControl.FindRunningBot(LockFile);
        var supervisor = BotServiceControl.FindRunningSupervisor(LockFile);
        var autostart = BotServiceControl.ManagedByAutostart(await BotServiceControl.GetAutostartStatusAsync(host, cancellationToken), LockFile);
        if(action == ServiceAction.Restart && !autostart && executable == null) {
            return MissingExecutable;
        }

        var steps = ServiceControlPlanner.Plan(action, host, autostart, bot.ProcessId, supervisor.ProcessId);
        if(steps.Count == 0) {
            return bot.Held || supervisor.Held
                ? new ServiceRunResult(false, "El bot está corriendo, pero no pude ver su PID: detenlo desde la terminal en que lo abriste.")
                : new ServiceRunResult(true, "El bot no está corriendo: no hay nada que detener.");
        }

        var failure = await ExecuteAsync(steps, cancellationToken);
        return failure ?? new ServiceRunResult(true, action == ServiceAction.Stop
            ? autostart ? "Listo: el bot quedó detenido y su arranque automático en pausa hasta que lo inicies de nuevo." : "Listo: el bot quedó detenido."
            : "Listo: el bot está arrancando. En unos segundos aparece su estado.");
    }

    public Task<AutostartStatus> GetAutostartAsync(CancellationToken cancellationToken = default) {
        var host = BotServiceControl.CurrentHost(_findBotExecutable() ?? BotServiceControl.BotProcessName);
        return BotServiceControl.GetAutostartStatusAsync(host, cancellationToken);
    }

    public async Task<ServiceRunResult> SetAutostartAsync(bool enabled, CancellationToken cancellationToken = default) {
        var executable = _findBotExecutable();
        if(enabled && executable == null) {
            return MissingExecutable;
        }

        var host = BotServiceControl.CurrentHost(executable ?? BotServiceControl.BotProcessName);
        var request = BotServiceControl.AutostartRequestFor(host, LockFile);
        if(AutostartCli.CustomDataRefusal(request) is { } refusal) {
            return new ServiceRunResult(false, refusal);
        }

        var steps = AutostartPlanner.Plan(enabled ? AutostartAction.On : AutostartAction.Off, request);
        var failure = await ExecuteAsync(steps, cancellationToken);
        if(failure != null) {
            return failure;
        }

        return new ServiceRunResult(true, enabled
            ? "Listo: el bot arranca solo y vuelve si se cae."
            : request.BotProcessId != null ? "Listo: el bot sigue corriendo, pero ya no vuelve solo." : "Listo: el bot ya no arranca solo.");
    }

    public async Task<BotRunMode> GetRunModeAsync(CancellationToken cancellationToken = default) {
        var host = BotServiceControl.CurrentHost(_findBotExecutable() ?? BotServiceControl.BotProcessName);
        var bot = BotServiceControl.FindRunningBot(LockFile);
        var supervisor = BotServiceControl.FindRunningSupervisor(LockFile);
        var autostart = BotServiceControl.ManagedByAutostart(await BotServiceControl.GetAutostartStatusAsync(host, cancellationToken), LockFile);
        return BotRunModes.Detect(bot.Held, supervisor.Held, autostart);
    }

    public async Task<ServiceRunResult> ResumeAsync(BotRunMode mode, CancellationToken cancellationToken = default) {
        if(mode == BotRunMode.NotRunning) {
            return new ServiceRunResult(true, "El bot no estaba corriendo: lo dejé detenido.");
        }

        var executable = _findBotExecutable();
        if(mode != BotRunMode.Autostart && executable == null) {
            return MissingExecutable;
        }

        var host = BotServiceControl.CurrentHost(executable ?? BotServiceControl.BotProcessName);
        var failure = await ExecuteAsync(ServiceControlPlanner.PlanResume(mode, host), cancellationToken);
        return failure ?? new ServiceRunResult(true, "Listo: el bot está arrancando otra vez.");
    }

    private static ServiceRunResult MissingExecutable { get; } = new(false, "No encontré el programa iaconector. Instálalo con el instalador de IAConector y vuelve a intentar.");

    private static async Task<ServiceRunResult?> ExecuteAsync(IReadOnlyList<ServiceStep> steps, CancellationToken cancellationToken) {
        foreach(var step in steps) {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await BotServiceControl.ExecuteAsync(step);
            if(!outcome.Succeeded) {
                return new ServiceRunResult(false, $"{step.Description}: {outcome.Problem ?? "no se pudo."}");
            }
        }

        return null;
    }
}

internal static class BotExecutable {

    public static string FileName => OperatingSystem.IsWindows() ? BotServiceControl.BotProcessName + ".exe" : BotServiceControl.BotProcessName;

    public static string? Find() {
        return Find(AppContext.BaseDirectory);
    }

    public static string? Find(string baseDirectory) {
        var fileName = FileName;
        var nextToMe = Path.Combine(baseDirectory, fileName);
        if(File.Exists(nextToMe)) {
            return nextToMe;
        }

        if(ExecutableLocator.Find(BotServiceControl.BotProcessName) is { } onPath && !ExecutableLocator.IsWindowsScriptShim(onPath)) {
            return onPath;
        }

        var installed = InstalledPath(fileName);
        return File.Exists(installed) ? installed : null;
    }

    private static string InstalledPath(string fileName) {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return UserConfigFile.CurrentPlatform switch {
            UserConfigPlatform.Windows => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "IAConector", fileName),
            UserConfigPlatform.MacOS => Path.Combine(home, "Library", "Application Support", "IAConector", "app", fileName),
            _ => Path.Combine(home, ".local", "share", "IAConector", "app", fileName)
        };
    }
}