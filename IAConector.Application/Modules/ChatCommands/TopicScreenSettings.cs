using System.Collections.Concurrent;

namespace IAConector.Application.Modules.ChatCommands;

public sealed class TopicScreenSettings {

    public const int MinLines = 10;
    public const int MaxLines = 200;

    private readonly ConcurrentDictionary<string, int> _lines = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _progress = new(StringComparer.Ordinal);

    public int? LinesFor(string conversationId) {
        return _lines.TryGetValue(conversationId, out var lines) ? lines : null;
    }

    public void Set(string conversationId, int lines) {
        _lines[conversationId] = Math.Clamp(lines, MinLines, MaxLines);
    }

    public bool ProgressOn(string conversationId) {
        return !_progress.TryGetValue(conversationId, out var on) || on;
    }

    public void SetProgress(string conversationId, bool on) {
        _progress[conversationId] = on;
    }
}
