namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrSessionManager {
    Task<IReadOnlyList<HerdrSession>> ListAsync(CancellationToken cancellationToken = default);

    Task<HerdrSession?> FindAsync(string numberOrPaneId, CancellationToken cancellationToken = default);

    bool IsAllowedDirectory(string path);

    Task<HerdrSessionReading?> ReadAsync(string numberOrPaneId, int? lines, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrRadarEntry>> BuildRadarAsync(CancellationToken cancellationToken = default);
}
