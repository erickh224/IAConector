using System.Collections.Concurrent;

namespace IAConector.Application.Modules.ChatCommands;

public sealed class UnboundTopicMemory {

    public static readonly TimeSpan HintInterval = TimeSpan.FromHours(6);
    public static readonly TimeSpan FolderPromptLifetime = TimeSpan.FromMinutes(15);

    private const int _maxRemembered = 500;
    private const string _ownerAudience = "owner";

    private readonly ConcurrentDictionary<string, DateTimeOffset> _hints = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _folderPrompts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _creating = new(StringComparer.Ordinal);

    public bool ShouldHint(string conversationId, bool forOwner, DateTimeOffset now) {
        var key = forOwner ? Key(conversationId, _ownerAudience) : conversationId;
        Trim(_hints, now - HintInterval);
        while(true) {
            if(!_hints.TryGetValue(key, out var last)) {
                if(_hints.TryAdd(key, now)) {
                    return true;
                }

                continue;
            }

            if(now - last < HintInterval) {
                return false;
            }

            if(_hints.TryUpdate(key, now, last)) {
                return true;
            }
        }
    }

    public void RememberName(string conversationId, string? name) {
        if(string.IsNullOrWhiteSpace(name)) {
            return;
        }

        if(_names.Count >= _maxRemembered && !_names.ContainsKey(conversationId)) {
            _names.Clear();
        }

        _names[conversationId] = name.Trim();
    }

    public string? NameOf(string conversationId) {
        return _names.TryGetValue(conversationId, out var name) ? name : null;
    }

    public void AwaitFolder(string conversationId, string userId, DateTimeOffset now) {
        Trim(_folderPrompts, now);
        _folderPrompts[Key(conversationId, userId)] = now + FolderPromptLifetime;
    }

    public bool IsAwaitingFolder(string conversationId, string userId, DateTimeOffset now) {
        return _folderPrompts.TryGetValue(Key(conversationId, userId), out var until) && now < until;
    }

    public void StopAwaitingFolder(string conversationId, string userId) {
        _folderPrompts.TryRemove(Key(conversationId, userId), out _);
    }

    public bool TryBeginCreate(string conversationId) {
        return _creating.TryAdd(conversationId, 0);
    }

    public void EndCreate(string conversationId) {
        _creating.TryRemove(conversationId, out _);
    }

    private static string Key(string conversationId, string userId) {
        return conversationId + "|" + userId;
    }

    private static void Trim(ConcurrentDictionary<string, DateTimeOffset> entries, DateTimeOffset olderThan) {
        if(entries.Count < _maxRemembered) {
            return;
        }

        foreach(var entry in entries.Where(e => e.Value < olderThan).ToList()) {
            entries.TryRemove(entry);
        }
    }
}
