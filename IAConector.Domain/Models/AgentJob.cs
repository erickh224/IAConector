using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("agent_jobs")]
public class AgentJob : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    [MaxLength(120)]
    public string SenderId { get; set; } = null!;

    public string PayloadJson { get; set; } = null!;

    [MaxLength(20)]
    public string Status { get; set; } = AgentJobStatus.Queued;

    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 3;

    [MaxLength(100)]
    public string? LockedBy { get; set; }

    public DateTime? LockedUntil { get; set; }

    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
