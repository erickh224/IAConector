namespace IAConector.Application.Modules.Mcp;

public enum McpServerReadiness {
    Ready,

    MissingCredentials,

    NeedsReconnect
}

internal static class McpServerReadinessRules {
    public static McpServerReadiness Of(IAConector.Domain.Models.McpServerConfig server) {
        if(server.NeedsReconnect) {
            return McpServerReadiness.NeedsReconnect;
        }

        return string.IsNullOrWhiteSpace(server.ProtectedAuthorizationToken) ? McpServerReadiness.MissingCredentials : McpServerReadiness.Ready;
    }
}
