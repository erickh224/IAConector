using System.Text;
using System.Text.Json;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed record ClaudeToolStep(string Tool, string Argument, string Icon) {

    public const int MaxArgumentChars = 80;

    private static readonly HashSet<string> _fileTools = new(StringComparer.Ordinal) { "Edit", "Write", "MultiEdit", "NotebookEdit", "Read" };
    private static readonly HashSet<string> _commandTools = new(StringComparer.Ordinal) { "Bash", "PowerShell" };
    private static readonly string[] _fallbackKeys = ["description", "file_path", "path", "pattern", "url", "query", "command", "skill"];

    public string Label(int maxArgumentChars = MaxArgumentChars) {
        return Argument.Length > 0 ? $"{Tool} {ShortArgument(maxArgumentChars)}" : Tool;
    }

    public string ShortArgument(int maxChars = MaxArgumentChars) {
        return Shorten(Argument, maxChars);
    }

    public static ClaudeToolStep From(JsonElement toolUse) {
        var name = Text(toolUse, "name");
        var input = toolUse.ValueKind == JsonValueKind.Object && toolUse.TryGetProperty("input", out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : default;
        var tool = name.StartsWith("mcp__", StringComparison.Ordinal) ? name["mcp__".Length..].Replace("__", " ", StringComparison.Ordinal) : name;
        return new ClaudeToolStep(OneLine(tool), OneLine(ArgumentOf(name, input)), IconOf(name));
    }

    private static string ArgumentOf(string name, JsonElement input) {
        if(input.ValueKind != JsonValueKind.Object) {
            return string.Empty;
        }

        if(_fileTools.Contains(name)) {
            return FileName(Text(input, "file_path") is { Length: > 0 } file ? file : Text(input, "notebook_path"));
        }

        var argument = name switch {
            _ when _commandTools.Contains(name) => Text(input, "command"),
            "Grep" or "Glob" => Text(input, "pattern"),
            "WebFetch" => Text(input, "url"),
            "WebSearch" => Text(input, "query"),
            "Task" or "Agent" => Text(input, "description"),
            "Skill" => Text(input, "skill"),
            _ => string.Empty
        };
        if(argument.Length > 0) {
            return argument;
        }

        foreach(var key in _fallbackKeys) {
            if(Text(input, key) is { Length: > 0 } found) {
                return key == "file_path" ? FileName(found) : found;
            }
        }

        return string.Empty;
    }

    private static string IconOf(string name) {
        return name switch {
            _ when _commandTools.Contains(name) => "🖥️",
            "Read" => "📖",
            "Edit" or "Write" or "MultiEdit" or "NotebookEdit" => "✏️",
            "Grep" or "Glob" => "🔎",
            "Task" or "Agent" => "🤖",
            "WebFetch" or "WebSearch" => "🌐",
            "Skill" => "🧩",
            "TodoWrite" => "📝",
            _ when name.StartsWith("mcp__", StringComparison.Ordinal) => "🔌",
            _ => "🔧"
        };
    }

    private static string FileName(string path) {
        return Path.GetFileName(path.Replace('\\', '/').TrimEnd('/'));
    }

    private static string Text(JsonElement json, string name) {
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string OneLine(string text) {
        var line = new StringBuilder(Math.Min(text.Length, MaxArgumentChars * 4));
        var space = false;
        foreach(var c in text) {
            if(char.IsControl(c) || char.IsWhiteSpace(c)) {
                space = line.Length > 0;
                continue;
            }

            if(space) {
                line.Append(' ');
                space = false;
            }

            line.Append(c);
            if(line.Length > MaxArgumentChars * 4) {
                break;
            }
        }

        return line.ToString();
    }

    private static string Shorten(string text, int maxChars) {
        return text.Length <= maxChars ? text : text[..Math.Max(1, maxChars - 1)].TrimEnd() + "…";
    }
}
