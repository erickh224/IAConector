namespace IAConector.Application.Modules.Mcp.Dtos;

/// <summary>Resultado de armar el link de autorización: la URL a la que el usuario tiene que ir en su navegador.</summary>
public sealed class McpOAuthAuthorizationStart {
    public required string AuthorizationUrl { get; init; }

    /// <summary>Verifier de PKCE — el caller lo tiene que guardar para el intercambio del código.</summary>
    public required string CodeVerifier { get; init; }
}

/// <summary>Flow OAuth pendiente entre "/mcp connect" y el callback que Linear pega en el navegador.</summary>
public sealed class PendingMcpOAuthFlow {
    public required string ServerName { get; init; }
    public required string CodeVerifier { get; init; }
    public required string RedirectUri { get; init; }
}
