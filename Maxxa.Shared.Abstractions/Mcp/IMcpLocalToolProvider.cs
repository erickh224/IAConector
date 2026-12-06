namespace Maxxa.Shared.Abstractions.Mcp;

/// <summary>
/// Puerto hacia los servers MCP que corren en esta máquina (stdio) — a diferencia de MCP remoto
/// (Linear, etc.), acá el transporte y el ciclo de vida del proceso los maneja este lado, no Anthropic.
/// </summary>
public interface IMcpLocalToolProvider {
    /// <summary>Tools de todos los servers locales habilitados, con nombre ya calificado (<c>mcp__server__tool</c>).</summary>
    Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default);

    /// <summary>Ejecuta una tool por su nombre calificado. Tira si el server no existe o no está habilitado.</summary>
    Task<McpToolCallResult> CallToolAsync(string qualifiedName, string argumentsJson, CancellationToken cancellationToken = default);

    /// <summary>Arranca (best-effort, no tira) los servers configurados con <c>AutoStart=true</c>. El resto queda lazy.</summary>
    Task WarmUpAsync(CancellationToken cancellationToken = default);
}
