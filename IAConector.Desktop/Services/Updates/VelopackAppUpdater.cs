using Avalonia.Threading;
using IAConector.Application.Services.Hosting;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace IAConector.Desktop.Services.Updates;

internal sealed class VelopackAppUpdater : IAppUpdater {

    private readonly UpdateManager _manager;

    public VelopackAppUpdater(string feedPath) {
        FeedPath = feedPath;
        _manager = new UpdateManager(new SimpleFileSource(new DirectoryInfo(feedPath)));
        Installation = _manager.IsInstalled && _manager.CurrentVersion is { } version
            ? new InstallInfo(true, version.ToString(), InstallRoot())
            : new InstallInfo(false, AppVersion.Current, null);
    }

    public InstallInfo Installation { get; }

    public string FeedPath { get; }

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken = default) {
        if(!Directory.Exists(FeedPath)) {
            throw new UpdateFeedMissingException(FeedPath);
        }

        var info = await _manager.CheckForUpdatesAsync();
        return info == null ? null : new AvailableUpdate(info.TargetFullRelease.Version.ToString(), info);
    }

    public Task DownloadAsync(AvailableUpdate update, Action<int> progress, CancellationToken cancellationToken = default) {
        return _manager.DownloadUpdatesAsync(Info(update), percent => Dispatcher.UIThread.Post(() => progress(percent)), cancellationToken);
    }

    public void ApplyAndRestart(AvailableUpdate update) {
        _manager.ApplyUpdatesAndRestart(Info(update).TargetFullRelease);
    }

    private static string? InstallRoot() {
        return VelopackLocator.IsCurrentSet ? VelopackLocator.Current.RootAppDir : Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
    }

    private static UpdateInfo Info(AvailableUpdate update) {
        return update.Payload as UpdateInfo ?? throw new InvalidOperationException("La actualización no viene de Velopack.");
    }
}