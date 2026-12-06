namespace IAConector.Application.Services.Agents;

/// <summary>
/// Recuerda el último session_id de Claude Code por (canal, conversación, repo), para que
/// <c>continue_session: true</c> pueda hacer <c>--resume</c> en vez de arrancar de cero.
/// En memoria a propósito: perderlo en un reinicio es aceptable, sólo corta la continuidad de UNA
/// tarea en curso, no rompe nada más.
/// </summary>
public interface IAgentTaskSessionTracker {
    string? TryGet(string channel, string conversationId, string repository);
    void Set(string channel, string conversationId, string repository, string sessionId);
}
