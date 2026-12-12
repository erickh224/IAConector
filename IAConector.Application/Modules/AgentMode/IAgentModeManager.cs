using IAConector.Domain.Models;

namespace IAConector.Application.Modules.AgentMode;

public interface IAgentModeManager {
    Task<bool> IsEnabledAsync(string channel, string conversationId, CancellationToken cancellationToken = default);

    Task<AgentModeState?> GetAsync(string channel, string conversationId, CancellationToken cancellationToken = default);

    Task SetEnabledAsync(string channel, string conversationId, bool enabled, CancellationToken cancellationToken = default);

    Task UpdateSessionAsync(string channel, string conversationId, string sessionId, CancellationToken cancellationToken = default);
}
