namespace IAConector.Application.Modules.ChatCommands;

/// <summary>
/// Lo que recibe el agente por un mensaje escrito en su tema. Si el mensaje responde o cita otro, la cita va antes
/// como bloque corto para que el agente sepa a qué se refiere; un /comando va sin cita, porque dejaría de serlo.
/// </summary>
public static class SessionTopicPrompt {

    public const int MaxQuoteChars = 600;
    public const int MaxQuoteLines = 12;

    public static string Build(string text, string? quotedText) {
        var forAgent = ChatCommandText.ForAgent(text);
        if(string.IsNullOrWhiteSpace(quotedText) || ChatCommandText.IsSlashCommand(forAgent)) {
            return forAgent;
        }

        return $"En respuesta a:\n{Quote(quotedText)}\n\n{forAgent}";
    }

    private static string Quote(string text) {
        var trimmed = text.Trim();
        var cut = trimmed.Length > MaxQuoteChars;
        if(cut) {
            trimmed = trimmed[..MaxQuoteChars].TrimEnd();
        }

        var lines = trimmed.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
        if(lines.Count > MaxQuoteLines) {
            lines = lines.Take(MaxQuoteLines).ToList();
            cut = true;
        }

        if(cut) {
            lines[^1] += " …";
        }

        return string.Join("\n", lines.Select(l => $"> {l}"));
    }
}
