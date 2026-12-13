using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services.Updates;

public interface IUpdateCoordinator {
    InstallInfo Installation { get; }

    string FeedPath { get; }

    Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken = default);

    Task<ServiceRunResult> UpdateAsync(AvailableUpdate update, Action<int> progress, CancellationToken cancellationToken = default);

    Task<ServiceRunResult?> ResumeAfterUpdateAsync(CancellationToken cancellationToken = default);
}

internal sealed class UpdateCoordinator : IUpdateCoordinator {

    private readonly IAppUpdater _updater;
    private readonly IBotServiceController _controller;
    private readonly IUpdateResumeStore _resume;

    public UpdateCoordinator(IAppUpdater updater, IBotServiceController controller, IUpdateResumeStore resume) {
        _updater = updater;
        _controller = controller;
        _resume = resume;
    }

    public InstallInfo Installation => _updater.Installation;

    public string FeedPath => _updater.FeedPath;

    public Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken = default) {
        return _updater.CheckAsync(cancellationToken);
    }

    public async Task<ServiceRunResult> UpdateAsync(AvailableUpdate update, Action<int> progress, CancellationToken cancellationToken = default) {
        await _updater.DownloadAsync(update, progress, cancellationToken);
        var mode = await _controller.GetRunModeAsync(cancellationToken);
        _resume.Save(mode);
        if(mode != BotRunMode.NotRunning) {
            var stopped = await _controller.RunAsync(ServiceAction.Stop, cancellationToken);
            if(!stopped.Succeeded) {
                _resume.Take();
                return new ServiceRunResult(false, $"No pude detener el bot antes de actualizar, así que no actualicé nada. {stopped.Message}");
            }
        }

        try {
            _updater.ApplyAndRestart(update);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) {
            var resumed = await ResumeAfterUpdateAsync(cancellationToken);
            var after = resumed is { Succeeded: false } ? $" Además, no pude volver a arrancar el bot: {resumed.Message}" : string.Empty;
            return new ServiceRunResult(false, $"No pude aplicar la actualización: {ex.Message}{after}");
        }

        return new ServiceRunResult(true, $"Aplicando la versión {update.Version}: la app se reinicia sola.");
    }

    public async Task<ServiceRunResult?> ResumeAfterUpdateAsync(CancellationToken cancellationToken = default) {
        var mode = _resume.Take();
        if(mode is not { } previous || previous == BotRunMode.NotRunning) {
            return null;
        }

        return await _controller.ResumeAsync(previous, cancellationToken);
    }
}