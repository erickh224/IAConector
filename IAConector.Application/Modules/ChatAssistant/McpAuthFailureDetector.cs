using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatAssistant;

/// <summary>
/// Reconoce el error de Anthropic cuando un MCP remoto rechaza las credenciales y arma los avisos para el chat.
/// El estado «hay que reconectarlo» vive en la base (McpServerConfig.NeedsReconnect), no acá.
/// </summary>
internal static partial class McpAuthFailureDetector {

    public static bool TryGetServerName(string errorMessage, out string serverName) {
        var match = McpAuthErrorPattern().Match(errorMessage);
        serverName = match.Success ? match.Groups["name"].Value : string.Empty;
        return match.Success;
    }

    /// <summary>Aviso del turno en que el conector falló: es la única vez que se avisa sin que lo pidan.</summary>
    public static string AuthFailedNotice(string serverName) {
        return $"(El conector {serverName} no autenticó: respondí sin él y no lo vuelvo a usar hasta que lo reconectes con /mcp connect {serverName}.)";
    }

    /// <summary>Aviso solo si el mensaje nombra un conector que no se puede usar; null si no nombra ninguno.</summary>
    public static string? UnavailableNotice(string userText, IReadOnlyCollection<string> unavailableServers) {
        if(string.IsNullOrWhiteSpace(userText) || unavailableServers.Count == 0) {
            return null;
        }

        var mentioned = unavailableServers
            .Where(name => Regex.IsMatch(userText, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToList();
        return mentioned.Count == 0
            ? null
            : string.Join('\n', mentioned.Select(name => $"(El conector {name} no está conectado, así que respondí sin él. Conéctalo con /mcp connect {name}.)"));
    }

    [GeneratedRegex(@"mcp_servers\[\d+\]\s+'(?<name>[^']+)':\s+Authentication error", RegexOptions.IgnoreCase)]
    private static partial Regex McpAuthErrorPattern();
}
