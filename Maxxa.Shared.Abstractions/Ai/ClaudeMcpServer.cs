namespace Maxxa.Shared.Abstractions.Ai;

/// <summary>
/// Un servidor MCP remoto para el <c>mcp_servers</c> de la Messages API. Anthropic se conecta
/// del lado de ellos: nuestro código nunca ejecuta estas tools, sólo las declara.
/// </summary>
public sealed class ClaudeMcpServer {
    public required string Name { get; init; }
    public required string Url { get; init; }

    /// <summary>Bearer token del server. Null = sin autenticación.</summary>
    public string? AuthorizationToken { get; init; }
}
