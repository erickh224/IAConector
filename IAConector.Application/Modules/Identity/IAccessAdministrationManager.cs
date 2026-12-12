using IAConector.Application.Modules.Identity.Dtos;

namespace IAConector.Application.Modules.Identity;

public interface IAccessAdministrationManager {
    Task<IReadOnlyList<AccessPerson>> ListAsync(bool pendingOnly, int limit, CancellationToken cancellationToken = default);

    Task<int> CountPendingAsync(CancellationToken cancellationToken = default);

    Task<AccessChange> ApplyAsync(AccessCommand command, AccessActor actor, CancellationToken cancellationToken = default);

    bool IsProtected(AccessPerson person, AccessActor actor);
}
