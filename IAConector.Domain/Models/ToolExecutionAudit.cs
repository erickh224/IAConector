using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

[Table("tool_execution_audits")]
public class ToolExecutionAudit : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    [MaxLength(120)]
    public string SenderId { get; set; } = null!;

    [MaxLength(200)]
    public string ToolName { get; set; } = null!;

    public string? ArgumentsSummary { get; set; }

    [MaxLength(20)]
    public string PolicyDecision { get; set; } = null!;

    [MaxLength(20)]
    public string Outcome { get; set; } = null!;

    public bool IsError { get; set; }

    public string? ResultSummary { get; set; }

    public DateTime CreatedAt { get; set; }
}
