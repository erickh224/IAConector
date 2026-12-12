using IAConector.Application.Modules.Mcp.Dtos;
using IAConector.Abstractions.Ai;

namespace IAConector.Application.Modules.Mcp;

public sealed record McpTurnServers(IReadOnlyList<ClaudeMcpServer> Ready, IReadOnlyList<string> Unavailable);

public interface IMcpServerManager {
    Task<McpTurnServers> GetTurnServersAsync(CancellationToken cancellationToken = default);

    Task MarkNeedsReconnectAsync(string name, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<McpServerSummary>> ListAsync(CancellationToken cancellationToken = default);

    Task<bool> SetEnabledAsync(string name, bool enabled, CancellationToken cancellationToken = default);

    Task BootstrapAsync(CancellationToken cancellationToken = default);

    Task<McpOAuthAuthorizationStart> PrepareOAuthAuthorizationAsync(string name, string redirectUri, string state, CancellationToken cancellationToken = default);

    Task<bool> CompleteOAuthAuthorizationAsync(string name, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default);
}
