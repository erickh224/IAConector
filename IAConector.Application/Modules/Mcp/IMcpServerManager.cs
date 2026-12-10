using IAConector.Application.Modules.Mcp.Dtos;
using Maxxa.Shared.Abstractions.Ai;

namespace IAConector.Application.Modules.Mcp;

/// <summary>Servers para un turno: los que se declaran a Claude y los habilitados que no se pueden usar.</summary>
public sealed record McpTurnServers(IReadOnlyList<ClaudeMcpServer> Ready, IReadOnlyList<string> Unavailable);

public interface IMcpServerManager {
    /// <summary>
    /// Servers habilitados para el turno. Solo los que tienen credenciales vigentes van en <c>ClaudeRequest.McpServers</c>
    /// (token ya descifrado); los habilitados sin credenciales o que hay que reconectar se informan aparte, por nombre.
    /// </summary>
    Task<McpTurnServers> GetTurnServersAsync(CancellationToken cancellationToken = default);

    /// <summary>El server rechazó las credenciales: queda marcado para reconectar y no se usa hasta entonces.</summary>
    Task MarkNeedsReconnectAsync(string name, CancellationToken cancellationToken = default);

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
