namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrSessionManager {
    Task<IReadOnlyList<HerdrSession>> ListAsync(CancellationToken cancellationToken = default);

    Task<HerdrSessionReading?> ReadAsync(string numberOrPaneId, int? lines, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrRadarEntry>> BuildRadarAsync(CancellationToken cancellationToken = default);
}
