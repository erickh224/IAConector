namespace IAConector.Application.Services.Agents;

public interface IAgentTaskSessionTracker {
    string? TryGet(string channel, string conversationId, string repository);
    void Set(string channel, string conversationId, string repository, string sessionId);
}
