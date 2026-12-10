namespace IAConector.Abstractions.Mcp;

public sealed class McpToolCallResult {
    public required string Text { get; init; }
    public bool IsError { get; init; }
}
