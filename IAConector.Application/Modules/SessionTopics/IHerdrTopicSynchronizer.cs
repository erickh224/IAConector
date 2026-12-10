using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Application.Modules.SessionTopics;

public interface IHerdrTopicSynchronizer {
    /// <summary>Deja un tema abierto por sesión abierta y cierra el de las que ya no están. No-op fuera del modo Forum.</summary>
    Task SyncAsync(IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken = default);
}
