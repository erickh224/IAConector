using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatAssistant;

internal static partial class McpAuthFailureDetector {

    public static bool TryGetServerName(string errorMessage, out string serverName) {
        var match = McpAuthErrorPattern().Match(errorMessage);
        serverName = match.Success ? match.Groups["name"].Value : string.Empty;
        return match.Success;
    }

    [GeneratedRegex(@"mcp_servers\[\d+\]\s+'(?<name>[^']+)':\s+Authentication error", RegexOptions.IgnoreCase)]
    private static partial Regex McpAuthErrorPattern();
}
