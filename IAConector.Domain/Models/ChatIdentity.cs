using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

/// <summary>
/// Una cuenta concreta en un canal (un user_id de Telegram, un teléfono de WhatsApp,
/// una casilla de correo). Es la credencial: el canal ya la autenticó por nosotros.
/// Agregar un canal nuevo es agregar filas acá, no cambiar el modelo.
/// </summary>
[Table("chat_identities")]
public class ChatIdentity : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    /// <summary>Nombre del canal (<c>Telegram</c>, <c>WhatsApp</c>, <c>GoogleChat</c>, …). Texto, no enum: sumar canales no debe requerir migración.</summary>
    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    /// <summary>Identificador estable que entrega el canal. En Telegram es <c>from.id</c>: numérico e inmutable. Nunca el @username.</summary>
    [MaxLength(120)]
    public string ExternalUserId { get; set; } = null!;

    /// <summary>Sólo informativo: el nombre visible puede cambiar en cualquier momento.</summary>
    [MaxLength(200)]
    public string? DisplayName { get; set; }

    /// <summary>El @usuario del canal, sin la arroba. Solo para reconocer a la persona: puede cambiar, nunca autoriza.</summary>
    [MaxLength(64)]
    public string? Username { get; set; }

    /// <summary>Ver <see cref="ChatIdentityStatus"/>.</summary>
    [MaxLength(30)]
    public string Status { get; set; } = ChatIdentityStatus.Pending;

    public Guid? PrincipalId { get; set; }

    [ForeignKey(nameof(PrincipalId))]
    public ChatPrincipal? Principal { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public int MessageCount { get; set; }

    /// <summary>Último motivo de rechazo, para diagnosticar sin leer logs.</summary>
    [MaxLength(60)]
    public string? LastDeniedOutcome { get; set; }

    public DateTime? LastDeniedAt { get; set; }

    /// <summary>Última vez que se le avisó a una identidad pendiente que espera aprobación: a lo más una vez al día.</summary>
    public DateTime? PendingNoticeAt { get; set; }
}
