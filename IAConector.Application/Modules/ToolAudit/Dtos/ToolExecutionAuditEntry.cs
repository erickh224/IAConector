namespace IAConector.Application.Modules.ToolAudit.Dtos;

public sealed class ToolExecutionAuditEntry {
    public required string Channel { get; init; }
    public required string ConversationId { get; init; }
    public required string SenderId { get; init; }
    public required string ToolName { get; init; }
    public string? ArgumentsSummary { get; init; }
    public required string PolicyDecision { get; init; }
    public required string Outcome { get; init; }
    public bool IsError { get; init; }
    public string? ResultSummary { get; init; }
}
