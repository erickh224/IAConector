using IAConector.Application.Modules.Mcp.Dtos;
using Maxxa.Shared.Abstractions.Ai;

namespace IAConector.Application.Modules.Mcp;

public interface IMcpServerManager {
    /// <summary>Servers habilitados, con el token ya descifrado — listos para <c>ClaudeRequest.McpServers</c>.</summary>
    Task<IReadOnlyList<ClaudeMcpServer>> GetEnabledServersAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<McpServerSummary>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Prende o apaga un server ya configurado. False si el nombre no existe.</summary>
    Task<bool> SetEnabledAsync(string name, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Sincroniza contra <c>Mcp:Servers</c> de la config. Idempotente; se llama al arrancar.</summary>
    Task BootstrapAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Arranca (o retoma) la conexión OAuth de un server: si todavía no tiene client_id hace
    /// discovery (RFC 8414/9728) + registro dinámico (RFC 7591) contra su authorization server,
    /// y en cualquier caso genera un par PKCE nuevo. Tira si el nombre no existe.
    /// </summary>
    Task<McpOAuthAuthorizationStart> PrepareOAuthAuthorizationAsync(string name, string redirectUri, string state, CancellationToken cancellationToken = default);

    /// <summary>Intercambia el código de autorización por access+refresh token y los guarda cifrados.</summary>
    Task<bool> CompleteOAuthAuthorizationAsync(string name, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default);
}
