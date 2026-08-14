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
}
