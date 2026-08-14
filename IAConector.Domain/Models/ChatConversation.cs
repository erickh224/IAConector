using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

/// <summary>
/// Política por conversación (chat, grupo o espacio).
/// Existe porque autorizar un grupo NO autoriza a las N personas que están adentro:
/// en grupos se exige conversación permitida <b>y</b> remitente autorizado.
/// </summary>
[Table("chat_conversations", Schema = "api")]
public class ChatConversation : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    /// <summary>Id de la conversación en el canal (chat_id en Telegram, space en Google Chat).</summary>
    [MaxLength(120)]
    public string ExternalConversationId { get; set; } = null!;

    /// <summary>Ver <see cref="ChatConversationKind"/>.</summary>
    [MaxLength(20)]
    public string Kind { get; set; } = ChatConversationKind.Direct;

    /// <summary>Ver <see cref="ChatConversationStatus"/>.</summary>
    [MaxLength(30)]
    public string Status { get; set; } = ChatConversationStatus.Pending;

    [MaxLength(200)]
    public string? Title { get; set; }

    /// <summary>
    /// Rol mínimo exigido para operar en esta conversación. Permite tener un grupo de sólo lectura
    /// aunque quien escriba sea <c>operator</c>: el permiso efectivo es el menor de los dos.
    /// </summary>
    [MaxLength(30)]
    public string? MinimumRole { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
}
