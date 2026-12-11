using System.Collections.Concurrent;

namespace IAConector.Application.Modules.ChatCommands;

/// <summary>Cuántas líneas de pantalla muestra cada tema (/monitor). Vive en memoria: tras un reinicio vuelve al valor por defecto.</summary>
public sealed class TopicScreenSettings {

    public const int MinLines = 10;
    public const int MaxLines = 200;

    private readonly ConcurrentDictionary<string, int> _lines = new(StringComparer.Ordinal);

    public int? LinesFor(string conversationId) {
        return _lines.TryGetValue(conversationId, out var lines) ? lines : null;
    }

    public void Set(string conversationId, int lines) {
        _lines[conversationId] = Math.Clamp(lines, MinLines, MaxLines);
    }
}
