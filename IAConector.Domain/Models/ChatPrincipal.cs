using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

/// <summary>
/// La persona, independiente del canal por el que escriba.
/// Acá vive el rol y el estado: una misma persona puede tener identidades en Telegram,
/// WhatsApp y correo, y todas heredan estos permisos.
/// </summary>
[Table("chat_principals", Schema = "api")]
public class ChatPrincipal : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(200)]
    public string? DisplayName { get; set; }

    /// <summary>Ver <see cref="ChatRoles"/>.</summary>
    [MaxLength(30)]
    public string Role { get; set; } = ChatRoles.Guest;

    /// <summary>Ver <see cref="ChatPrincipalStatus"/>.</summary>
    [MaxLength(30)]
    public string Status { get; set; } = ChatPrincipalStatus.Active;

    /// <summary>True si el principal fue creado desde configuración (owners de bootstrap).</summary>
    public bool IsSystemManaged { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Identidad del canal que aprobó el alta (external_user_id), para auditoría.</summary>
    [MaxLength(120)]
    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public ICollection<ChatIdentity> Identities { get; set; } = [];
}
