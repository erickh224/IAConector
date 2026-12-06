namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrSessionManager {
    Task<IReadOnlyList<HerdrSession>> ListAsync(CancellationToken cancellationToken = default);

    /// <param name="selector">Número de <see cref="ListAsync"/> o pane id de herdr (ej. <c>w3:p2</c>).</param>
    Task<HerdrSessionReading?> ReadAsync(string selector, int? lines, CancellationToken cancellationToken = default);
}
