using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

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

    [MaxLength(256)]
    public string? ReplyToMessageId { get; set; }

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

    public string? PermissionChoicesJson { get; set; }

    public string? PendingNotice { get; set; }

    public int DeliveryAttempts { get; set; }

    public DateTime? EndedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
