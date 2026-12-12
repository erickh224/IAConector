using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatCommands;

internal sealed record TrustDialogState(bool OnYes, IReadOnlyList<string> Keys);

internal static partial class TrustDialog {

    private const int _questionLinesAbove = 15;
    private const int _cursorDistance = 4;

    public static TrustDialogState? Read(string? screen) {
        var lines = (screen ?? string.Empty).ReplaceLineEndings("\n").Split('\n');
        var yes = Array.FindLastIndex(lines, l => YesOption().IsMatch(l));
        if(yes < 0) {
            return null;
        }

        var above = string.Join(" ", lines[Math.Max(0, yes - _questionLinesAbove)..yes]);
        if(!TrustWord().IsMatch(above)) {
            return null;
        }

        var cursor = -1;
        for(var i = Math.Max(0, yes - _cursorDistance); i <= Math.Min(lines.Length - 1, yes + _cursorDistance); i++) {
            if(CursorLine().IsMatch(lines[i])) {
                cursor = i;
            }
        }

        if(cursor < 0) {
            return null;
        }

        var distance = yes - cursor;
        return new TrustDialogState(distance == 0, Enumerable.Repeat(distance > 0 ? "down" : "up", Math.Abs(distance)).ToList());
    }

    [GeneratedRegex(@"Yes, (I trust this folder|proceed)")]
    private static partial Regex YesOption();

    [GeneratedRegex(@"\btrust\b", RegexOptions.IgnoreCase)]
    private static partial Regex TrustWord();

    [GeneratedRegex(@"^\s*[│|]?\s*❯")]
    private static partial Regex CursorLine();
}
