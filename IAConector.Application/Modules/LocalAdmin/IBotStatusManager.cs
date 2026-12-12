using IAConector.Abstractions.LocalControl;

namespace IAConector.Application.Modules.LocalAdmin;

public interface IBotStatusManager {
    Task<BotStatusInfo> GetAsync(CancellationToken cancellationToken = default);
}
