using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("chat_identities")]
public class ChatIdentity : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ExternalUserId { get; set; } = null!;

    [MaxLength(200)]
    public string? DisplayName { get; set; }

    [MaxLength(64)]
    public string? Username { get; set; }

    [MaxLength(30)]
    public string Status { get; set; } = ChatIdentityStatus.Pending;

    public Guid? PrincipalId { get; set; }

    [ForeignKey(nameof(PrincipalId))]
    public ChatPrincipal? Principal { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public int MessageCount { get; set; }

    [MaxLength(60)]
    public string? LastDeniedOutcome { get; set; }

    public DateTime? LastDeniedAt { get; set; }

    public DateTime? PendingNoticeAt { get; set; }
}
