using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatCommands;

/// <summary>
/// Lectura de un /comando escrito en el chat. Telegram agrega «@bot» al comando que se elige del menú en un grupo
/// (/limpiar@mi_bot), así que el sufijo sale antes de compararlo o de mandárselo al agente. «//» es el escape: el
/// texto va al agente con una sola barra aunque el bot tenga un comando con ese nombre.
/// </summary>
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

    /// <summary>Lo que recibe el agente: «//x» pasa a «/x» y «/x@bot» a «/x»; el resto, tal cual.</summary>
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
