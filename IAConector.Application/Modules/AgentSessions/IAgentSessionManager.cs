using IAConector.Domain.Models;
using IAConector.Abstractions.Ai;

namespace IAConector.Application.Modules.AgentSessions;

public interface IAgentSessionManager {
    Task<AgentSession> GetOrCreateActiveAsync(string channel, string conversationId, Guid? principalId, string? model, CancellationToken cancellationToken = default);

    Task<List<ClaudeMessage>> GetHistoryAsync(Guid sessionId, int maxMessages, CancellationToken cancellationToken = default);

    Task AppendUserMessageAsync(AgentSession session, string text, CancellationToken cancellationToken = default);

    Task AppendAssistantMessageAsync(AgentSession session, ClaudeResponse response, CancellationToken cancellationToken = default);

    Task<AgentSession?> CloseActiveAsync(string channel, string conversationId, string reason, CancellationToken cancellationToken = default);

    Task<AgentSession?> GetActiveAsync(string channel, string conversationId, CancellationToken cancellationToken = default);
}
