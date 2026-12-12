namespace IAConector.Application.Modules.HerdrSessions;

internal static class AgentScreenTrimmer {

    private const string _recapMarker = "recap:";
    private const string _jumpToBottomOverlay = "Jump to bottom (ctrl+End) ↓";
    private const string _idleCompactionNotice = "Compacted while idle";
    private const int _rightAlignedHintIndent = 40;
    private const int _minRuleLength = 10;

    public static string StripChrome(string text) {
        var lines = SplitLines(text);
        var rules = new List<int>();
        for(var i = 0; i < lines.Length; i++) {
            if(IsRule(lines[i])) {
                rules.Add(i);
            }
        }

        var end = rules.Count switch {
            0 => lines.Length,
            1 => rules[0],
            _ => rules[^2]
        };

        var kept = lines
            .Take(end)
            .Select(line => line.Replace(_jumpToBottomOverlay, string.Empty, StringComparison.Ordinal).TrimEnd())
            .Where(line => !IsRightAlignedHint(line) && !line.Contains(_idleCompactionNotice, StringComparison.Ordinal));
        return string.Join('\n', kept).TrimEnd();
    }

    public static string? ExtractRecap(string text) {
        var lines = SplitLines(text);
        var index = Array.FindLastIndex(lines, line => line.Contains(_recapMarker, StringComparison.OrdinalIgnoreCase));
        if(index < 0) {
            return null;
        }

        var first = lines[index];
        var parts = new List<string> {
            first[(first.IndexOf(_recapMarker, StringComparison.OrdinalIgnoreCase) + _recapMarker.Length)..].Trim()
        };
        for(var i = index + 1; i < lines.Length && IsRecapContinuation(lines[i]); i++) {
            parts.Add(lines[i].Trim());
        }

        var recap = string.Join(' ', parts.Where(part => part.Length > 0));
        return recap.Length > 0 ? recap : null;
    }

    public static string Tail(string text, int maxLines) {
        var lines = SplitLines(text)
            .Where(line => line.Trim().Length > 0 && !IsToolResultLine(line))
            .ToList();
        return string.Join('\n', lines.Skip(Math.Max(0, lines.Count - maxLines)).Select(line => line.TrimEnd()));
    }

    private static string[] SplitLines(string text) {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    }

    private static int Indent(string line) {
        return line.Length - line.TrimStart(' ').Length;
    }

    private static bool IsRecapContinuation(string line) {
        var trimmed = line.Trim();
        return Indent(line) is >= 2 and <= 4
            && trimmed.Length > 0
            && (char.IsLetterOrDigit(trimmed[0]) || trimmed[0] is '«' or '(' or '"' or '\'' or '`' or '¿' or '¡');
    }

    private static bool IsRightAlignedHint(string line) {
        return Indent(line) >= _rightAlignedHintIndent;
    }

    private static bool IsToolResultLine(string line) {
        return line.TrimStart().StartsWith('⎿');
    }

    private static bool IsRule(string line) {
        return line.TrimStart().TakeWhile(c => c is '─' or '━' or '═').Count() >= _minRuleLength;
    }
}
