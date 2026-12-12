using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatCommands;

public static partial class ChatCommandText {

    public static bool TryParse(string? text, out string name, out string arguments) {
        name = string.Empty;
        arguments = string.Empty;
        var trimmed = text?.Trim() ?? string.Empty;
        if(!trimmed.StartsWith('/') || trimmed.StartsWith("//", StringComparison.Ordinal)) {
            return false;
        }

        var match = CommandPattern().Match(trimmed);
        if(!match.Success) {
            return false;
        }

        name = match.Groups["name"].Value.ToLowerInvariant();
        arguments = trimmed[match.Length..].Trim();
        return true;
    }

    public static string ForAgent(string text) {
        var trimmed = text.Trim();
        if(trimmed.StartsWith("//", StringComparison.Ordinal)) {
            return trimmed[1..];
        }

        return BotSuffixPattern().Replace(trimmed, "$1", 1);
    }

    public static bool IsSlashCommand(string text) {
        return text.TrimStart().StartsWith('/');
    }

    [GeneratedRegex(@"^/(?<name>[^\s@/]+)(?:@\w+)?(?=\s|$)")]
    private static partial Regex CommandPattern();

    [GeneratedRegex(@"^(/[^\s@/]+)@\w+(?=\s|$)")]
    private static partial Regex BotSuffixPattern();
}
