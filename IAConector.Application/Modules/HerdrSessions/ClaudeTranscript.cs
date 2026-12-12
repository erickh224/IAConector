using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>Un turno del transcript: del prompt humano al siguiente.</summary>
/// <param name="Prompt">Lo que escribió el humano; null si el turno empezó antes del byte desde el que se leyó.</param>
/// <param name="Answer">Lo que escribió el agente después de su última herramienta; si no escribió nada después, su último texto.</param>
/// <param name="Open">La última herramienta no terminó: sigue trabajando o espera un permiso.</param>
/// <param name="Lead">Con <paramref name="Open"/>, lo que escribió desde la última herramienta que terminó.</param>
/// <param name="Start">Byte donde empieza el turno en el archivo: desde ahí se relee si aún no se pudo avisar.</param>
/// <param name="LastStep">La última herramienta que usó, con su argumento ("Edit a.cs", "Bash dotnet test").</param>
internal sealed record ClaudeTranscriptTurn(
    string? Prompt,
    string Answer,
    int Steps,
    IReadOnlyList<string> Edited,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    bool Open,
    string Lead,
    long Start = 0,
    string LastStep = "",
    long End = 0);

/// <param name="End">Byte siguiente a la última línea completa: desde ahí se retoma sin perder la que estaba a medio escribir.</param>
internal sealed record ClaudeTranscriptRead(IReadOnlyList<ClaudeTranscriptTurn> Turns, long End);

/// <summary>
/// Lee la respuesta de un agente Claude Code desde su transcript (~/.claude/projects/&lt;proyecto&gt;/&lt;sesión&gt;.jsonl)
/// en vez de la pantalla: el texto llega entero, sin cortes de línea ni adornos de la terminal.
/// </summary>
internal static partial class ClaudeTranscript {

    private const int MaxEditedInFooter = 3;
    private const int LastStepArgumentChars = 50;
    private const long LastTurnScanBytes = 2 * 1024 * 1024;

    private static readonly HashSet<string> EditTools = new(StringComparer.Ordinal) { "Edit", "Write", "MultiEdit", "NotebookEdit" };

    public static string DefaultProjectsRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects");

    /// <summary>
    /// Una carpeta de proyectos que no se puede recorrer (sin permisos, borrada a mitad) cuenta como transcript no
    /// encontrado: la respuesta sale de la pantalla. El error se pasa a <paramref name="onUnreadable"/> para anotarlo.
    /// </summary>
    public static string? FindPath(string projectsRoot, string sessionId, Action<Exception>? onUnreadable = null, Func<string, IEnumerable<string>>? listProjects = null) {
        if(string.IsNullOrWhiteSpace(sessionId) || sessionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Directory.Exists(projectsRoot)) {
            return null;
        }

        try {
            return (listProjects ?? Directory.EnumerateDirectories)(projectsRoot)
                .Select(project => Path.Combine(project, $"{sessionId}.jsonl"))
                .FirstOrDefault(File.Exists);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            onUnreadable?.Invoke(ex);
            return null;
        }
    }

    public static long Size(string? file) {
        try {
            return file != null && File.Exists(file) ? new FileInfo(file).Length : 0;
        } catch(IOException) {
            return 0;
        }
    }

    /// <summary>Dónde empieza el último turno, buscado en los últimos <see cref="LastTurnScanBytes"/>; el largo del archivo si no hay ninguno.</summary>
    public static long LastTurnStart(string file) {
        var size = Size(file);
        var turns = ReadTurnsAfter(file, Math.Max(0, size - LastTurnScanBytes)).Turns;
        return turns.Count > 0 ? turns[^1].Start : size;
    }

    /// <summary>Dónde termina el primer turno escrito desde <paramref name="offset"/>: donde empieza el segundo, o el largo del archivo si no hay otro.</summary>
    public static long FirstTurnEnd(string file, long offset) {
        var turns = ReadTurnsAfter(file, offset).Turns;
        return turns.Count > 1 ? turns[1].Start : Size(file);
    }

    /// <summary>Los turnos escritos desde <paramref name="offset"/>; con <paramref name="limit"/>, solo hasta ese byte.</summary>
    public static ClaudeTranscriptRead ReadTurnsAfter(string file, long offset, long? limit = null) {
        var (turns, end) = BuildTurns(file, offset, limit);
        var summaries = turns.Select(Summarize).Where(t => t.Prompt != null || t.Steps > 0 || t.Answer.Length > 0).ToList();
        for(var i = 0; i < summaries.Count; i++) {
            summaries[i] = summaries[i] with { End = i + 1 < summaries.Count ? summaries[i + 1].Start : end };
        }

        return new ClaudeTranscriptRead(summaries, end);
    }

    public static IReadOnlyList<ClaudeToolStep> ReadSteps(string file, long from, long to) {
        var (turns, _) = BuildTurns(file, from, to);
        return turns.FirstOrDefault()?.Events.Where(e => e.Tool != null).Select(e => ClaudeToolStep.From(e.Tool!.Value)).ToList() ?? [];
    }

    private static (List<TurnBuilder> Turns, long End) BuildTurns(string file, long offset, long? limit) {
        var (lines, end) = CompleteLines(file, offset, limit);
        var turns = new List<TurnBuilder>();
        TurnBuilder? current = null;

        foreach(var (line, lineStart) in lines) {
            var entry = Parse(line);
            if(entry is not { } json) {
                continue;
            }

            var prompt = PromptText(json);
            if(prompt != null) {
                current = new TurnBuilder(prompt, lineStart);
                turns.Add(current);
            } else if(IsMain(json, "assistant") && Content(json) is { ValueKind: JsonValueKind.Array } blocks) {
                foreach(var block in blocks.EnumerateArray()) {
                    var type = GetString(block, "type");
                    if(type == "text" && GetString(block, "text").Trim() is { Length: > 0 } text) {
                        current ??= Begin(turns, lineStart);
                        current.Events.Add(new TurnEvent(text, null));
                    } else if(type == "tool_use") {
                        current ??= Begin(turns, lineStart);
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

        return (turns, end);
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
    /// El texto de un prompt humano, o null. No cuentan los envoltorios que arma Claude Code (&lt;command-name&gt;,
    /// &lt;local-command-stdout&gt;, &lt;system-reminder&gt;, &lt;task-notification&gt;, &lt;artifact-content-authored-by-others/&gt;…),
    /// los mensajes de sistema (isMeta), el resumen de una sesión continuada, los resultados de herramientas ni
    /// "[Request interrupted…". El texto pegado sí es del humano: sale sin su &lt;pasted_content&gt;.
    /// </summary>
    internal static string? PromptText(JsonElement json) {
        if(!IsMain(json, "user") || IsTrue(json, "isMeta") || IsTrue(json, "isCompactSummary")) {
            return null;
        }

        var content = Content(json);
        string raw;
        var images = 0;
        if(content is { ValueKind: JsonValueKind.String }) {
            raw = content.Value.GetString()!.Trim();
        } else if(content is { ValueKind: JsonValueKind.Array } blocks && blocks.GetArrayLength() > 0) {
            var items = blocks.EnumerateArray().ToList();
            if(items.Any(b => GetString(b, "type") == "tool_result")) {
                return null;
            }

            raw = string.Join("\n", items.Where(b => GetString(b, "type") == "text").Select(b => GetString(b, "text"))).Trim();
            images = items.Count(b => GetString(b, "type") == "image");
        } else {
            return null;
        }

        if((raw.Length == 0 && images == 0) || IsHarnessText(raw)) {
            return null;
        }

        var text = PastedContent().Replace(raw, "$1").Trim();
        var imageNote = images == 0 ? string.Empty : images == 1 ? "[1 imagen]" : $"[{images} imágenes]";
        var prompt = string.Join(" ", new[] { text, imageNote }.Where(s => s.Length > 0));
        return prompt.Length > 0 ? prompt : null;
    }

    private static bool IsHarnessText(string text) {
        return WrapperTag().IsMatch(text)
            || text.StartsWith("[Request interrupted", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("This session is being continued from a previous conversation", StringComparison.OrdinalIgnoreCase);
    }

    private static (List<(string Line, long At)> Lines, long End) CompleteLines(string file, long offset, long? limit) {
        var start = Math.Max(0, offset);
        byte[] buffer;
        try {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = limit is { } until ? Math.Min(stream.Length, Math.Max(start, until)) : stream.Length;
            if(length <= start) {
                return ([], Math.Min(start, stream.Length));
            }

            stream.Seek(start, SeekOrigin.Begin);
            buffer = new byte[length - start];
            stream.ReadExactly(buffer);
        } catch(IOException) {
            return ([], start);
        } catch(UnauthorizedAccessException) {
            return ([], start);
        }

        var lines = new List<(string, long)>();
        var position = 0;
        while(true) {
            var newline = Array.IndexOf(buffer, (byte)'\n', position);
            if(newline < 0) {
                break;
            }

            lines.Add((Encoding.UTF8.GetString(buffer, position, newline - position), start + position));
            position = newline + 1;
        }

        return (lines, start + position);
    }

    private static TurnBuilder Begin(List<TurnBuilder> turns, long at) {
        var turn = new TurnBuilder(null, at);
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
            if(EditedFile(tool) is { Length: > 0 } name && !edited.Contains(name)) {
                edited.Add(name);
            }
        }

        var lastStep = lastTool < 0 ? string.Empty : StepLabel(turn.Events[lastTool].Tool!.Value);
        return new ClaudeTranscriptTurn(turn.Prompt, answer, toolIndexes.Count, edited, turn.StartedAt, turn.EndedAt, open, lead, turn.Start, lastStep);
    }

    private static string? EditedFile(JsonElement tool) {
        if(!EditTools.Contains(GetString(tool, "name")) || !tool.TryGetProperty("input", out var input)) {
            return null;
        }

        var path = GetString(input, "file_path") is { Length: > 0 } filePath ? filePath : GetString(input, "notebook_path");
        return Path.GetFileName(path.Replace('\\', '/').TrimEnd('/'));
    }

    private static string StepLabel(JsonElement tool) {
        return ClaudeToolStep.From(tool).Label(LastStepArgumentChars);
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

    [GeneratedRegex(@"^<[a-z-]+\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex WrapperTag();

    [GeneratedRegex(@"<pasted_content\b[^>]*>\r?\n?(.*?)\r?\n?</pasted_content\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex PastedContent();

    private sealed record TurnEvent(string? Text, JsonElement? Tool);

    private sealed class TurnBuilder(string? prompt, long start) {
        public string? Prompt { get; } = prompt;
        public long Start { get; } = start;
        public List<TurnEvent> Events { get; } = [];
        public HashSet<string> Results { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? EndedAt { get; set; }
    }
}
