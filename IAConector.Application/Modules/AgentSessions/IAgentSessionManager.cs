using IAConector.Domain.Models;
using Maxxa.Shared.Abstractions.Ai;

namespace IAConector.Application.Modules.AgentSessions;

public interface IAgentSessionManager {
    /// <summary>Devuelve la sesión activa del chat, creándola si no existe o si la anterior venció por inactividad.</summary>
    Task<AgentSession> GetOrCreateActiveAsync(string channel, string conversationId, Guid? principalId, string? model, CancellationToken cancellationToken = default);

    /// <summary>Historial listo para mandar a la API, en orden y acotado a los últimos N turnos.</summary>
    Task<List<ClaudeMessage>> GetHistoryAsync(Guid sessionId, int maxMessages, CancellationToken cancellationToken = default);

    Task AppendUserMessageAsync(AgentSession session, string text, CancellationToken cancellationToken = default);

    Task AppendAssistantMessageAsync(AgentSession session, ClaudeResponse response, CancellationToken cancellationToken = default);

    /// <summary>Cierra la sesión activa del chat. Devuelve la que se cerró, o null si no había.</summary>
    Task<AgentSession?> CloseActiveAsync(string channel, string conversationId, string reason, CancellationToken cancellationToken = default);

    Task<AgentSession?> GetActiveAsync(string channel, string conversationId, CancellationToken cancellationToken = default);
}
