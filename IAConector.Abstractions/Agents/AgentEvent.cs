namespace IAConector.Abstractions.Agents;

public enum AgentEventKind {
    Started,
    AssistantText,
    ToolUse,
    ToolResult,
    Completed,
    Failed
}

public sealed class AgentEvent {
    public required AgentEventKind Kind { get; init; }

    public string? SessionId { get; init; }

    public string? Text { get; init; }

    public string? ToolName { get; init; }
    public string? ToolUseId { get; init; }
    public string? ToolInputJson { get; init; }
    public string? ToolResultText { get; init; }
    public bool ToolIsError { get; init; }

    public double? TotalCostUsd { get; init; }
    public string? StopReason { get; init; }
}
