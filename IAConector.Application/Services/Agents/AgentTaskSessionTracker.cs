using System.Collections.Concurrent;

namespace IAConector.Application.Services.Agents;

internal sealed class AgentTaskSessionTracker : IAgentTaskSessionTracker {

    private static readonly TimeSpan _entryTtl = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<string, (string SessionId, DateTime ExpiresAtUtc)> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public string? TryGet(string channel, string conversationId, string repository) {
        var key = BuildKey(channel, conversationId, repository);
        if(!_sessions.TryGetValue(key, out var entry)) {
            return null;
        }

        if(entry.ExpiresAtUtc < DateTime.UtcNow) {
            _sessions.TryRemove(key, out _);
            return null;
        }

        return entry.SessionId;
    }

    public void Set(string channel, string conversationId, string repository, string sessionId) {
        var key = BuildKey(channel, conversationId, repository);
        _sessions[key] = (sessionId, DateTime.UtcNow.Add(_entryTtl));
    }

    private static string BuildKey(string channel, string conversationId, string repository) {
        return $"{channel}:{conversationId}:{repository}".ToLowerInvariant();
    }
}
