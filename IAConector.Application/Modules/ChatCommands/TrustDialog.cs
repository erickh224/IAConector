using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatCommands;

/// <param name="OnYes">El cursor ya está en la opción de confiar: basta Enter.</param>
/// <param name="Keys">Flechas para llevar el cursor a esa opción.</param>
internal sealed record TrustDialogState(bool OnYes, IReadOnlyList<string> Keys);

/// <summary>
/// El aviso de Claude Code al abrir una carpeta nueva («Do you trust the files in this folder?»). Se reconoce por la
/// opción «Yes, I trust this folder» (o «Yes, proceed») con la palabra trust poco antes, y el cursor ❯ cerca.
/// </summary>
internal static partial class TrustDialog {

    private const int QuestionLinesAbove = 15;
    private const int CursorDistance = 4;

    public static TrustDialogState? Read(string? screen) {
        var lines = (screen ?? string.Empty).ReplaceLineEndings("\n").Split('\n');
        var yes = Array.FindLastIndex(lines, l => YesOption().IsMatch(l));
        if(yes < 0) {
            return null;
        }

        var above = string.Join(" ", lines[Math.Max(0, yes - QuestionLinesAbove)..yes]);
        if(!TrustWord().IsMatch(above)) {
            return null;
        }

        var cursor = -1;
        for(var i = Math.Max(0, yes - CursorDistance); i <= Math.Min(lines.Length - 1, yes + CursorDistance); i++) {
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
