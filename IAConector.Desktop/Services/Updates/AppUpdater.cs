namespace IAConector.Desktop.Services.Updates;

public sealed record InstallInfo(bool IsInstalled, string Version, string? RootDirectory);

public sealed record AvailableUpdate(string Version, object? Payload = null);

public interface IAppUpdater {
    InstallInfo Installation { get; }

    string FeedPath { get; }

    Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken = default);

    Task DownloadAsync(AvailableUpdate update, Action<int> progress, CancellationToken cancellationToken = default);

    void ApplyAndRestart(AvailableUpdate update);
}

public sealed class UpdateFeedMissingException(string feedPath) : Exception($"No encontré la carpeta de actualizaciones {feedPath}.") {
    public string FeedPath { get; } = feedPath;
}