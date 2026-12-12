using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("chat_conversations")]
public class ChatConversation : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ExternalConversationId { get; set; } = null!;

    [MaxLength(20)]
    public string Kind { get; set; } = ChatConversationKind.Direct;

    [MaxLength(30)]
    public string Status { get; set; } = ChatConversationStatus.Pending;

    [MaxLength(200)]
    public string? Title { get; set; }

    [MaxLength(30)]
    public string? MinimumRole { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
}
