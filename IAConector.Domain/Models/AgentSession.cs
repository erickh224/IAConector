using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

/// <summary>
/// Una conversación con memoria. Agrupa los turnos de un chat para poder reenviar
/// el historial en cada request: la API de Claude es stateless.
/// </summary>
[Table("agent_sessions", Schema = "api")]
public class AgentSession : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    /// <summary>Quién es el dueño de la sesión, si estaba identificado.</summary>
    public Guid? PrincipalId { get; set; }

    /// <summary>Ver <see cref="AgentSessionStatus"/>.</summary>
    [MaxLength(20)]
    public string Status { get; set; } = AgentSessionStatus.Active;

    [MaxLength(80)]
    public string? Model { get; set; }

    [MaxLength(200)]
    public string? Title { get; set; }

    public int MessageCount { get; set; }
    public int TotalInputTokens { get; set; }
    public int TotalOutputTokens { get; set; }
    public int TotalCacheReadTokens { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastActivityAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    /// <summary>Motivo del cierre: comando del usuario, inactividad, etc.</summary>
    [MaxLength(60)]
    public string? ClosedReason { get; set; }

    public ICollection<AgentMessage> Messages { get; set; } = [];
}
