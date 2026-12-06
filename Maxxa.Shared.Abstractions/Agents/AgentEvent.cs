namespace Maxxa.Shared.Abstractions.Agents;

public enum AgentEventKind {
    Started,
    AssistantText,
    ToolUse,
    ToolResult,
    Completed,
    Failed
}

/// <summary>Un evento de una corrida de <see cref="ILocalAgentRunner"/> (mapeado del stream-json real de Claude Code).</summary>
public sealed class AgentEvent {
    public required AgentEventKind Kind { get; init; }

    /// <summary>Sirve para <c>--resume</c> en un mensaje posterior de la misma tarea.</summary>
    public string? SessionId { get; init; }

    public string? Text { get; init; }

    public string? ToolName { get; init; }
    public string? ToolUseId { get; init; }
    public string? ToolInputJson { get; init; }
    public string? ToolResultText { get; init; }
    public bool ToolIsError { get; init; }

    /// <summary>Sólo en <see cref="AgentEventKind.Completed"/>/<see cref="AgentEventKind.Failed"/>.</summary>
    public double? TotalCostUsd { get; init; }
    public string? StopReason { get; init; }
}
