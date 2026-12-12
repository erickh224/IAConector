namespace IAConector.Abstractions.Mcp;

public sealed class McpToolDescriptor {
    public required string ServerName { get; init; }
    public required string ToolName { get; init; }

    public required string QualifiedName { get; init; }

    public string? Description { get; init; }
    public object InputSchema { get; init; } = new Dictionary<string, object> { ["type"] = "object" };
}
