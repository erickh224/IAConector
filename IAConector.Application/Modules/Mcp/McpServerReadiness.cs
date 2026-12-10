namespace IAConector.Application.Modules.Mcp;

public enum McpServerReadiness {
    Ready,

    /// <summary>Habilitado pero sin token: Anthropic lo rechazaría en cada turno.</summary>
    MissingCredentials,

    /// <summary>Rechazó sus credenciales en un turno anterior; espera /mcp connect o un token nuevo.</summary>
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
