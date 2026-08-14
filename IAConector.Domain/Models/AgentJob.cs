using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

/// <summary>
/// Un mensaje entrante pendiente de procesar, en cola durable. Reemplaza el <c>Task.Run</c>
/// fire-and-forget: si el proceso muere a mitad de un turno, el trabajo queda acá y se retoma
/// al reiniciar, en vez de desaparecer sin dejar rastro.
/// </summary>
[Table("agent_jobs", Schema = "api")]
public class AgentJob : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    [MaxLength(120)]
    public string SenderId { get; set; } = null!;

    /// <summary>El <c>InboundChatMessage</c> serializado. Liviano: sin bytes de adjuntos, sólo referencias.</summary>
    public string PayloadJson { get; set; } = null!;

    /// <summary>Ver <see cref="AgentJobStatus"/>.</summary>
    [MaxLength(20)]
    public string Status { get; set; } = AgentJobStatus.Queued;

    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Identificador del worker que tiene el lease (para diagnóstico, no para exclusión mutua: eso lo da <c>LockedUntil</c> + <c>FOR UPDATE SKIP LOCKED</c>).</summary>
    [MaxLength(100)]
    public string? LockedBy { get; set; }

    /// <summary>Vencimiento del lease. Si un worker muere sin liberar el job, otro lo reclama pasado este momento.</summary>
    public DateTime? LockedUntil { get; set; }

    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
