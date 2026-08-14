using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>Un turno de una <see cref="AgentSession"/>.</summary>
[Table("agent_messages", Schema = "api")]
public class AgentMessage : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    [ForeignKey(nameof(SessionId))]
    public AgentSession? Session { get; set; }

    /// <summary>Orden dentro de la sesión. Empieza en 1.</summary>
    public int Sequence { get; set; }

    /// <summary><c>user</c> o <c>assistant</c>.</summary>
    [MaxLength(20)]
    public string Role { get; set; } = null!;

    /// <summary>Texto plano, para leer la conversación sin parsear JSON.</summary>
    public string? Text { get; set; }

    /// <summary>
    /// Bloques crudos del turno del asistente. Se reenvían **sin modificar**: los bloques
    /// <c>thinking</c> vienen firmados y editarlos hace que la API rechace el turno.
    /// </summary>
    public string? RawContentJson { get; set; }

    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }

    [MaxLength(40)]
    public string? StopReason { get; set; }

    public DateTime CreatedAt { get; set; }
}
