using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services;

public sealed record BotProcessState(bool Running, int? ProcessId);

public sealed record ServiceRunResult(bool Succeeded, string Message);

public interface IBotServiceController {
    Task<BotProcessState> GetStateAsync(CancellationToken cancellationToken = default);

    Task<ServiceRunResult> RunAsync(ServiceAction action, CancellationToken cancellationToken = default);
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

    public Task<BotProcessState> GetStateAsync(CancellationToken cancellationToken = default) {
        var bot = BotServiceControl.FindRunningBot(_environment.Current.Locations.InstanceLockFile);
        return Task.FromResult(new BotProcessState(bot.Held, bot.ProcessId));
    }

    public async Task<ServiceRunResult> RunAsync(ServiceAction action, CancellationToken cancellationToken = default) {
        var executable = _findBotExecutable();
        var host = BotServiceControl.CurrentHost(executable ?? BotServiceControl.BotProcessName);
        var bot = BotServiceControl.FindRunningBot(_environment.Current.Locations.InstanceLockFile);
        var autostart = await BotServiceControl.IsAutostartInstalledAsync(host);
        if(action == ServiceAction.Restart && !autostart && executable == null) {
            return new ServiceRunResult(false, "No encontré el programa iaconector. Instálalo con el instalador de IAConector y vuelve a intentar.");
        }

        var steps = ServiceControlPlanner.Plan(action, host, autostart, bot.ProcessId);
        if(steps.Count == 0) {
            return bot.Held
                ? new ServiceRunResult(false, "El bot está corriendo, pero no pude ver su PID: detenlo desde la terminal en que lo abriste.")
                : new ServiceRunResult(true, "El bot no está corriendo y no hay arranque automático instalado: no hay nada que detener.");
        }

        foreach(var step in steps) {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await BotServiceControl.ExecuteAsync(step);
            if(!outcome.Succeeded) {
                return new ServiceRunResult(false, $"{step.Description}: {outcome.Problem ?? "no se pudo."}");
            }
        }

        return new ServiceRunResult(true, action == ServiceAction.Stop
            ? autostart ? "Listo: el bot quedó detenido y su arranque automático en pausa hasta que lo inicies de nuevo." : "Listo: el bot quedó detenido."
            : "Listo: el bot está arrancando. En unos segundos aparece su estado.");
    }
}

internal static class BotExecutable {

    public static string? Find() {
        var fileName = OperatingSystem.IsWindows() ? BotServiceControl.BotProcessName + ".exe" : BotServiceControl.BotProcessName;
        var nextToMe = Path.Combine(AppContext.BaseDirectory, fileName);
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