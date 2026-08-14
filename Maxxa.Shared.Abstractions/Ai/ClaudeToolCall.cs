namespace Maxxa.Shared.Abstractions.Ai;

public sealed class ClaudeToolCall {
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string InputJson { get; init; }
}
