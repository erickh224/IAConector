using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

[Table("agent_messages")]
public class AgentMessage : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    [ForeignKey(nameof(SessionId))]
    public AgentSession? Session { get; set; }

    public int Sequence { get; set; }

    [MaxLength(20)]
    public string Role { get; set; } = null!;

    public string? Text { get; set; }

    public string? RawContentJson { get; set; }

    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }

    [MaxLength(40)]
    public string? StopReason { get; set; }

    public DateTime CreatedAt { get; set; }
}
