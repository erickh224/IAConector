using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Application.Modules.SessionTopics;

public interface IHerdrTopicSynchronizer {
    /// <summary>
    /// Deja un tema abierto por sesión abierta y cierra (o borra, según ForumOnSessionClosed) el de las que
    /// faltan varios ciclos seguidos. No-op fuera del modo Forum.
    /// </summary>
    Task SyncAsync(IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken = default);

    /// <summary>
    /// La sesión tiene actividad nueva y su tema ya no existe (lo borraron a mano). La primera vez lo recrea y
    /// devuelve su dirección; si ya se había recreado, deja la sesión silenciada y devuelve null.
    /// </summary>
    Task<ChatAddress?> RecoverDeletedTopicAsync(HerdrSession session, CancellationToken cancellationToken = default);
}
