namespace IAConector.Application.Modules.ChatCommands;

public static class AgentKeys {

    public const int MaxPerCommand = 10;

    private static readonly Dictionary<string, string> _known = new(StringComparer.OrdinalIgnoreCase) {
        ["enter"] = "enter",
        ["esc"] = "esc",
        ["escape"] = "esc",
        ["tab"] = "tab",
        ["shift+tab"] = "shift+tab",
        ["up"] = "up",
        ["arriba"] = "up",
        ["down"] = "down",
        ["abajo"] = "down",
        ["left"] = "left",
        ["izquierda"] = "left",
        ["right"] = "right",
        ["derecha"] = "right",
        ["space"] = "space",
        ["espacio"] = "space",
        ["ctrl+c"] = "ctrl+c",
        ["1"] = "1",
        ["2"] = "2",
        ["3"] = "3",
        ["4"] = "4",
        ["5"] = "5",
        ["6"] = "6",
        ["7"] = "7",
        ["8"] = "8",
        ["9"] = "9"
    };

    public const string Listed = "enter, esc, tab, shift+tab, up, down, left, right, space, ctrl+c y 1 a 9";

    public static bool TryParse(string text, out IReadOnlyList<string> keys, out string? rejected) {
        var parsed = new List<string>();
        rejected = null;
        foreach(var token in text.Split((char[])[' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries)) {
            if(!_known.TryGetValue(token, out var key)) {
                rejected = token;
                keys = [];
                return false;
            }

            parsed.Add(key);
        }

        keys = parsed;
        return parsed.Count > 0;
    }
}
