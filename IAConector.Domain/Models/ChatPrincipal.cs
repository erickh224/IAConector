using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("chat_principals")]
public class ChatPrincipal : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(200)]
    public string? DisplayName { get; set; }

    [MaxLength(30)]
    public string Role { get; set; } = ChatRoles.Guest;

    [MaxLength(30)]
    public string Status { get; set; } = ChatPrincipalStatus.Active;

    public bool IsSystemManaged { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    [MaxLength(120)]
    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public ICollection<ChatIdentity> Identities { get; set; } = [];
}
