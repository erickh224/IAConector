using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// Instrucción enviada a una sesión de herdr y su seguimiento (cola, permiso pendiente, aviso final por entregar),
/// para retomarla tras un reinicio. La sesión se identifica por TerminalId; PaneId es dónde estaba la última vez.
/// EndedAt marca las terminadas, que se guardan un tiempo para reconocer sus botones viejos.
/// </summary>
[Table("herdr_delegations")]
public class HerdrDelegationRecord : IHasCreationTime, IHasModificationTime {
    [Key]
    [MaxLength(16)]
    public string Id { get; set; } = null!;

    [MaxLength(60)]
    public string? TerminalId { get; set; }

    [MaxLength(60)]
    public string PaneId { get; set; } = null!;

    [MaxLength(128)]
    public string SessionName { get; set; } = null!;

    public int Number { get; set; }

    public string Instruction { get; set; } = null!;

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    [MaxLength(120)]
    public string UserId { get; set; } = null!;

    /// <summary>Mensaje del usuario al que responde el aviso final.</summary>
    [MaxLength(256)]
    public string? ReplyToMessageId { get; set; }

    /// <summary>Queued, Typing (escribiéndose en la sesión), Sent, Blocked o Finished (aviso final por entregar).</summary>
    [MaxLength(20)]
    public string State { get; set; } = null!;

    public bool Direct { get; set; }

    public DateTime? SentAt { get; set; }

    public DateTime? ResumedAt { get; set; }

    public long SentSeq { get; set; }

    public bool SawActivity { get; set; }

    [MaxLength(1024)]
    public string? TranscriptFile { get; set; }

    public long TranscriptMark { get; set; }

    public int PromptVersion { get; set; }

    public string? PermissionSignature { get; set; }

    /// <summary>JSON tecla → texto de los botones de la última pregunta de permiso.</summary>
    public string? PermissionChoicesJson { get; set; }

    public string? PendingNotice { get; set; }

    public int DeliveryAttempts { get; set; }

    public DateTime? EndedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
