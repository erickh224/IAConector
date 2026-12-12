namespace IAConector.Abstractions.Mcp;

public interface IMcpLocalToolProvider {
    Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default);

    Task<McpToolCallResult> CallToolAsync(string qualifiedName, string argumentsJson, CancellationToken cancellationToken = default);

    Task WarmUpAsync(CancellationToken cancellationToken = default);
}
