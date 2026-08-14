using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

[Table("chat_interactions", Schema = "api")]
public class ChatInteraction : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    public string Channel { get; set; } = null!;
    public string ConversationId { get; set; } = null!;
    public string SenderId { get; set; } = null!;
    public string? InboundText { get; set; }
    public string? AttachmentMime { get; set; }
    public int? ExtractedTextLength { get; set; }
    public string? OutboundText { get; set; }
    public string? ClaudeModel { get; set; }
    public int? TokensInput { get; set; }
    public int? TokensOutput { get; set; }
    public string Status { get; set; } = null!;
    public string? ErrorMessage { get; set; }

    /// <summary>Si el remitente estaba autorizado al momento del mensaje.</summary>
    public bool Authorized { get; set; } = true;

    /// <summary>Resultado del control de acceso. Ver <see cref="Tools.ChatAccessOutcome"/>.</summary>
    [MaxLength(60)]
    public string? AccessOutcome { get; set; }

    /// <summary>Rol efectivo del remitente. Ver <see cref="Tools.ChatRoles"/>.</summary>
    [MaxLength(30)]
    public string? SenderRole { get; set; }

    public Guid? PrincipalId { get; set; }
    public DateTime CreatedAt { get; set; }
}
