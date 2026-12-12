using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.SessionTopics;

public interface IHerdrTopicSynchronizer {
    Task<IReadOnlyList<HerdrSessionTopic>> SyncAsync(IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken = default);

    Task<ChatAddress?> RecoverDeletedTopicAsync(HerdrSession session, CancellationToken cancellationToken = default);

    Task<bool> ReserveForNewTabAsync(string paneId, long threadId, string name, CancellationToken cancellationToken = default);

    Task ReleaseReservationAsync(long threadId, CancellationToken cancellationToken = default);

    Task<bool> BindExistingAsync(HerdrSession session, long threadId, string name, CancellationToken cancellationToken = default);
}

public sealed record HerdrSessionTopic(HerdrSession Session, SessionTopicLink Topic);
