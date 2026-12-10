using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>Un turno del transcript: del prompt humano al siguiente.</summary>
/// <param name="Prompt">Lo que escribió el humano; null si el turno empezó antes del byte desde el que se leyó.</param>
/// <param name="Answer">Lo que escribió el agente después de su última herramienta; si no escribió nada después, su último texto.</param>
/// <param name="Open">La última herramienta no terminó: sigue trabajando o espera un permiso.</param>
/// <param name="Lead">Con <paramref name="Open"/>, lo que escribió desde la última herramienta que terminó.</param>
internal sealed record ClaudeTranscriptTurn(
    string? Prompt,
    string Answer,
    int Steps,
    IReadOnlyList<string> Edited,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    bool Open,
    string Lead);

/// <param name="End">Byte siguiente a la última línea completa: desde ahí se retoma sin perder la que estaba a medio escribir.</param>
internal sealed record ClaudeTranscriptRead(IReadOnlyList<ClaudeTranscriptTurn> Turns, long End);

/// <summary>
/// Lee la respuesta de un agente Claude Code desde su transcript (~/.claude/projects/&lt;proyecto&gt;/&lt;sesión&gt;.jsonl)
/// en vez de la pantalla: el texto llega entero, sin cortes de línea ni adornos de la terminal.
/// </summary>
internal static partial class ClaudeTranscript {

    private const int MaxEditedInFooter = 3;

    private static readonly HashSet<string> EditTools = new(StringComparer.Ordinal) { "Edit", "Write", "MultiEdit", "NotebookEdit" };

    public static string DefaultProjectsRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects");

    public static string? FindPath(string projectsRoot, string sessionId) {
        if(string.IsNullOrWhiteSpace(sessionId) || sessionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Directory.Exists(projectsRoot)) {
            return null;
        }

        return Directory.EnumerateDirectories(projectsRoot)
            .Select(project => Path.Combine(project, $"{sessionId}.jsonl"))
            .FirstOrDefault(File.Exists);
    }

    public static long Size(string? file) {
        try {
            return file != null && File.Exists(file) ? new FileInfo(file).Length : 0;
        } catch(IOException) {
            return 0;
        }
    }

    public static ClaudeTranscriptRead ReadTurnsAfter(string file, long offset) {
        var (lines, end) = CompleteLines(file, offset);
        var turns = new List<TurnBuilder>();
        TurnBuilder? current = null;

        foreach(var line in lines) {
            var entry = Parse(line);
            if(entry is not { } json) {
                continue;
            }

            var prompt = PromptText(json);
            if(prompt != null) {
                current = new TurnBuilder(prompt);
                turns.Add(current);
            } else if(IsMain(json, "assistant") && Content(json) is { ValueKind: JsonValueKind.Array } blocks) {
                foreach(var block in blocks.EnumerateArray()) {
                    var type = GetString(block, "type");
                    if(type == "text" && GetString(block, "text").Trim() is { Length: > 0 } text) {
                        current ??= Begin(turns);
                        current.Events.Add(new TurnEvent(text, null));
                    } else if(type == "tool_use") {
                        current ??= Begin(turns);
                        current.Events.Add(new TurnEvent(null, block.Clone()));
                    }
                }
            } else if(current != null && IsMain(json, "user") && Content(json) is { ValueKind: JsonValueKind.Array } results) {
                foreach(var block in results.EnumerateArray().Where(b => GetString(b, "type") == "tool_result")) {
                    current.Results.Add(GetString(block, "tool_use_id"));
                }
            }

            if(current != null && json.TryGetProperty("timestamp", out var stamp) && DateTimeOffset.TryParse(stamp.GetString(), out var at)) {
                current.StartedAt ??= at;
                current.EndedAt = current.EndedAt is { } last && last > at ? last : at;
            }
        }

        var summaries = turns.Select(Summarize).Where(t => t.Prompt != null || t.Steps > 0 || t.Answer.Length > 0).ToList();
        return new ClaudeTranscriptRead(summaries, end);
    }

    /// <summary>"⏱ 7 min · 23 pasos · ✏️ a.cs, b.cs +2".</summary>
    public static string Footer(ClaudeTranscriptTurn turn) {
        var parts = new List<string>();
        if(turn is { StartedAt: { } start, EndedAt: { } end } && end >= start) {
            parts.Add($"⏱ {Elapsed(end - start)}");
        }

        if(turn.Steps > 0) {
            parts.Add($"{turn.Steps} {(turn.Steps == 1 ? "paso" : "pasos")}");
        }

        if(turn.Edited.Count > 0) {
            var more = turn.Edited.Count > MaxEditedInFooter ? $" +{turn.Edited.Count - MaxEditedInFooter}" : string.Empty;
            parts.Add($"✏️ {string.Join(", ", turn.Edited.Take(MaxEditedInFooter))}{more}");
        }

        return string.Join(" · ", parts);
    }

    public static string Elapsed(TimeSpan elapsed) {
        if(elapsed.TotalSeconds < 60) {
            return $"{Math.Max(1, (int)elapsed.TotalSeconds)} s";
        }

        return elapsed.TotalMinutes < 60
            ? $"{(int)elapsed.TotalMinutes} min"
            : $"{(int)elapsed.TotalHours} h {elapsed.Minutes} min";
    }

    /// <summary>
    /// El texto de un prompt humano, o null. No cuentan los envoltorios (&lt;command-name&gt;, &lt;task-notification&gt;…),
    /// los mensajes de sistema (isMeta), el resumen de /compact, los resultados de herramientas ni "[Request interrupted…".
    /// </summary>
    internal static string? PromptText(JsonElement json) {
        if(!IsMain(json, "user") || IsTrue(json, "isMeta") || IsTrue(json, "isCompactSummary")) {
            return null;
        }

        var content = Content(json);
        if(content is { ValueKind: JsonValueKind.String }) {
            var text = content.Value.GetString()!.Trim();
            return text.Length > 0 && !WrapperTag().IsMatch(text) ? text : null;
        }

        if(content is not { ValueKind: JsonValueKind.Array } blocks || blocks.GetArrayLength() == 0) {
            return null;
        }

        var items = blocks.EnumerateArray().ToList();
        if(items.Any(b => GetString(b, "type") == "tool_result")) {
            return null;
        }

        var joined = string.Join("\n", items.Where(b => GetString(b, "type") == "text").Select(b => GetString(b, "text"))).Trim();
        var images = items.Count(b => GetString(b, "type") == "image");
        if((joined.Length == 0 && images == 0) || joined.StartsWith("[Request interrupted", StringComparison.OrdinalIgnoreCase) || WrapperTag().IsMatch(joined)) {
            return null;
        }

        var imageNote = images == 0 ? string.Empty : images == 1 ? "[1 imagen]" : $"[{images} imágenes]";
        return string.Join(" ", new[] { joined, imageNote }.Where(s => s.Length > 0));
    }

    private static (List<string> Lines, long End) CompleteLines(string file, long offset) {
        var start = Math.Max(0, offset);
        byte[] buffer;
        try {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if(stream.Length <= start) {
                return ([], Math.Min(start, stream.Length));
            }

            stream.Seek(start, SeekOrigin.Begin);
            buffer = new byte[stream.Length - start];
            stream.ReadExactly(buffer);
        } catch(IOException) {
            return ([], start);
        } catch(UnauthorizedAccessException) {
            return ([], start);
        }

        var lines = new List<string>();
        var position = 0;
        while(true) {
            var newline = Array.IndexOf(buffer, (byte)'\n', position);
            if(newline < 0) {
                break;
            }

            lines.Add(Encoding.UTF8.GetString(buffer, position, newline - position));
            position = newline + 1;
        }

        return (lines, start + position);
    }

    private static TurnBuilder Begin(List<TurnBuilder> turns) {
        var turn = new TurnBuilder(null);
        turns.Add(turn);
        return turn;
    }

    private static ClaudeTranscriptTurn Summarize(TurnBuilder turn) {
        var toolIndexes = turn.Events.Select((e, i) => (e, i)).Where(x => x.e.Tool != null).Select(x => x.i).ToList();
        var lastTool = toolIndexes.Count > 0 ? toolIndexes[^1] : -1;
        var afterLastTool = TextsFrom(turn, lastTool + 1);
        var answer = afterLastTool.Count > 0 ? string.Join("\n\n", afterLastTool) : TextsFrom(turn, 0).LastOrDefault() ?? string.Empty;
        var open = lastTool >= 0 && !turn.Results.Contains(ToolId(turn.Events[lastTool]));

        var lead = string.Empty;
        if(open) {
            var finished = toolIndexes.Where(i => turn.Results.Contains(ToolId(turn.Events[i]))).DefaultIfEmpty(-1).Last();
            lead = string.Join("\n\n", TextsFrom(turn, finished + 1));
        }

        var edited = new List<string>();
        foreach(var tool in toolIndexes.Select(i => turn.Events[i].Tool!.Value)) {
            if(!EditTools.Contains(GetString(tool, "name")) || !tool.TryGetProperty("input", out var input)) {
                continue;
            }

            var path = GetString(input, "file_path") is { Length: > 0 } filePath ? filePath : GetString(input, "notebook_path");
            var name = Path.GetFileName(path.Replace('\\', '/').TrimEnd('/'));
            if(name.Length > 0 && !edited.Contains(name)) {
                edited.Add(name);
            }
        }

        return new ClaudeTranscriptTurn(turn.Prompt, answer, toolIndexes.Count, edited, turn.StartedAt, turn.EndedAt, open, lead);
    }

    private static List<string> TextsFrom(TurnBuilder turn, int index) {
        return turn.Events.Skip(index).Where(e => e.Text != null).Select(e => e.Text!).ToList();
    }

    private static string ToolId(TurnEvent toolEvent) {
        return GetString(toolEvent.Tool!.Value, "id");
    }

    private static JsonElement? Parse(string line) {
        if(string.IsNullOrWhiteSpace(line)) {
            return null;
        }

        try {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        } catch(JsonException) {
            return null;
        }
    }

    private static bool IsMain(JsonElement json, string type) {
        return GetString(json, "type") == type && !IsTrue(json, "isSidechain");
    }

    private static JsonElement? Content(JsonElement json) {
        return json.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object && message.TryGetProperty("content", out var content)
            ? content
            : null;
    }

    private static bool IsTrue(JsonElement json, string name) {
        return json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }

    private static string GetString(JsonElement json, string name) {
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    [GeneratedRegex(@"^<[a-z-]+>", RegexOptions.IgnoreCase)]
    private static partial Regex WrapperTag();

    private sealed record TurnEvent(string? Text, JsonElement? Tool);

    private sealed class TurnBuilder(string? prompt) {
        public string? Prompt { get; } = prompt;
        public List<TurnEvent> Events { get; } = [];
        public HashSet<string> Results { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? EndedAt { get; set; }
    }
}
