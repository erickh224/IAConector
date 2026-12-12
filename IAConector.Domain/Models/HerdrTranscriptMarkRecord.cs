using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace IAConector.Domain.Models;

[Table("herdr_transcript_marks")]
public class HerdrTranscriptMarkRecord {
    [Key]
    [MaxLength(60)]
    public string TerminalId { get; set; } = null!;

    [MaxLength(1024)]
    public string TranscriptFile { get; set; } = null!;

    public long Mark { get; set; }

    public long? ClaimFrom { get; set; }

    public long? ClaimTo { get; set; }

    public DateTime? ClaimedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
