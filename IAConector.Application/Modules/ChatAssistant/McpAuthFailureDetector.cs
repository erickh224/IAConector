using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.ChatAssistant;

internal static partial class McpAuthFailureDetector {

    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(30);

    private static readonly ConcurrentDictionary<string, DateTimeOffset> FailedUntil = new(StringComparer.OrdinalIgnoreCase);

    public static bool TryGetServerName(string errorMessage, out string serverName) {
        var match = McpAuthErrorPattern().Match(errorMessage);
        serverName = match.Success ? match.Groups["name"].Value : string.Empty;
        return match.Success;
    }

    public static void MarkFailed(string serverName, DateTimeOffset now) {
        FailedUntil[serverName] = now + Cooldown;
    }

    public static bool IsCoolingDown(string serverName, DateTimeOffset now) {
        return FailedUntil.TryGetValue(serverName, out var until) && until > now;
    }

    [GeneratedRegex(@"mcp_servers\[\d+\]\s+'(?<name>[^']+)':\s+Authentication error", RegexOptions.IgnoreCase)]
    private static partial Regex McpAuthErrorPattern();
}
