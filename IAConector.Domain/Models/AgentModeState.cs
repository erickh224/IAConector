using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

[Table("agent_mode_states")]
public class AgentModeState : IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    public bool Enabled { get; set; }

    public string? ClaudeSessionId { get; set; }

    public DateTime? LastActivityAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
