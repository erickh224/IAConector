namespace IAConector.Application.Modules.Mcp.Dtos;

public sealed class McpOAuthAuthorizationStart {
    public required string AuthorizationUrl { get; init; }

    public required string CodeVerifier { get; init; }
}

public sealed class PendingMcpOAuthFlow {
    public required string ServerName { get; init; }
    public required string CodeVerifier { get; init; }
    public required string RedirectUri { get; init; }
}
