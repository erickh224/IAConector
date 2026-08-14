namespace Maxxa.Shared.Abstractions.Ai;

public sealed class ClaudeToolDefinition {
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required object InputSchema { get; init; }
}
