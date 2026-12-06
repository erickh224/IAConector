namespace IAConector.Domain.Tools;

/// <summary>Cómo se autentica un <c>McpServerConfig</c> contra su server remoto.</summary>
public static class McpAuthKind {
    /// <summary>Sin autenticación.</summary>
    public const string None = "none";

    /// <summary>Bearer token fijo, puesto a mano en config. No expira desde nuestro punto de vista.</summary>
    public const string Static = "static";

    /// <summary>OAuth 2.0 con refresh automático (descubrimiento + registro dinámico de cliente + PKCE).</summary>
    public const string OAuth = "oauth";
}
