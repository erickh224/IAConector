using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record AgentTurn(IReadOnlyList<string> Actions, string? Reply);

public sealed record AgentPermissionOption(string Key, string Label);

public sealed record AgentPermissionPrompt(string Question, IReadOnlyList<AgentPermissionOption> Options);

internal static partial class AgentTurnReader {

    private const string BlockMarker = "● ";
    private const string PromptMarker = "❯ ";
    private const int MaxQuestionLines = 8;
    private const int PermissionScanLines = 40;
    private const int PermissionFallbackLines = 12;

    public static AgentTurn ReadLastTurn(string content, int maxReplyChars) {
        var lines = SplitLines(content);
        var start = Array.FindLastIndex(lines, line => line.StartsWith(PromptMarker, StringComparison.Ordinal) && line[PromptMarker.Length..].Trim().Length > 0);

        var actions = new List<string>();
        var blocks = new List<List<string>>();
        List<string>? current = null;
        for(var i = start + 1; i < lines.Length; i++) {
            var line = lines[i].TrimEnd();
            if(line.StartsWith(BlockMarker, StringComparison.Ordinal)) {
                var body = line[BlockMarker.Length..].Trim();
                if(IsAction(body)) {
                    actions.Add(body);
                    current = null;
                } else {
                    current = [body];
                    blocks.Add(current);
                }
            } else if(line.Length == 0) {
                current?.Add(string.Empty);
            } else if(line.StartsWith("  ", StringComparison.Ordinal)) {
                if(current != null && !line.TrimStart().StartsWith('⎿')) {
                    current.Add(line[2..]);
                }
            } else {
                current = null;
            }
        }

        var reply = blocks.Count == 0 ? null : string.Join('\n', blocks[^1]).Trim();
        if(reply != null && reply.Length > maxReplyChars) {
            reply = reply[..Math.Max(1, maxReplyChars)].TrimEnd() + "…";
        }

        return new AgentTurn(actions, string.IsNullOrEmpty(reply) ? null : reply);
    }

    public static AgentPermissionPrompt? ReadPermissionPrompt(string screen) {
        var lines = SplitLines(screen).Select(StripBoxBorder).ToList();
        var scanStart = Math.Max(0, lines.Count - PermissionScanLines);

        var options = new List<(int Index, AgentPermissionOption Option)>();
        for(var i = lines.Count - 1; i >= scanStart; i--) {
            var match = OptionPattern().Match(lines[i]);
            if(!match.Success) {
                if(options.Count > 0) {
                    break;
                }

                continue;
            }

            options.Insert(0, (i, new AgentPermissionOption(match.Groups["key"].Value, match.Groups["label"].Value.Trim())));
            if(match.Groups["key"].Value == "1") {
                break;
            }
        }

        if(options.Count < 2 || options[0].Option.Key != "1" || !IsConsecutive(options.Select(o => o.Option.Key))) {
            return null;
        }

        var question = new List<string>();
        for(var i = options[0].Index - 1; i >= scanStart && question.Count < MaxQuestionLines; i--) {
            var line = lines[i].Trim();
            if(IsFrameLine(line)) {
                break;
            }

            if(line.Length > 0) {
                question.Insert(0, line);
            }
        }

        return new AgentPermissionPrompt(string.Join('\n', question), options.Select(o => o.Option).ToList());
    }

    public static string PermissionFallbackText(string screen) {
        return AgentScreenTrimmer.Tail(screen, PermissionFallbackLines);
    }

    /// <summary>
    /// Identifica lo que se le mostró al usuario: una pregunta de AskUserQuestion (<see cref="AgentAskDialog.Signature"/>),
    /// la pregunta y las opciones de un permiso sin espacios de más o, si no se reconoce un diálogo, las últimas líneas
    /// que se muestran en su lugar.
    /// </summary>
    public static string PermissionSignature(string screen) {
        if(AgentAskReader.Read(screen) is { } ask) {
            return ask.Signature;
        }

        var prompt = ReadPermissionPrompt(screen);
        if(prompt == null) {
            return CollapseWhitespace(PermissionFallbackText(screen));
        }

        var options = prompt.Options.Select(o => $"{o.Key}. {CollapseWhitespace(o.Label)}");
        return string.Join('\n', [CollapseWhitespace(prompt.Question), .. options]);
    }

    private static string CollapseWhitespace(string text) {
        return WhitespacePattern().Replace(text, " ").Trim();
    }

    private static bool IsConsecutive(IEnumerable<string> keys) {
        var expected = 1;
        foreach(var key in keys) {
            if(key != expected.ToString(System.Globalization.CultureInfo.InvariantCulture)) {
                return false;
            }

            expected++;
        }

        return true;
    }

    private static bool IsAction(string body) {
        return ToolCallPattern().IsMatch(body) || CollapsedToolPattern().IsMatch(body);
    }

    private static bool IsFrameLine(string trimmed) {
        return trimmed.StartsWith('╭') || trimmed.StartsWith('╰') || trimmed.TakeWhile(c => c is '─' or '━' or '═' or '╌').Count() >= 10;
    }

    private static string StripBoxBorder(string line) {
        return line.Trim().Trim('│').TrimEnd();
    }

    private static string[] SplitLines(string text) {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    }

    [GeneratedRegex(@"^[A-Z][\w\.\-]*\(.*\)$")]
    private static partial Regex ToolCallPattern();

    [GeneratedRegex(@"\(ctrl\+o to expand\)$")]
    private static partial Regex CollapsedToolPattern();

    [GeneratedRegex(@"^\s*(?:[❯›>]\s*)?(?<key>\d)\.\s+(?<label>.+)$")]
    private static partial Regex OptionPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
