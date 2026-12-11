using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace IAConector.Domain.Models;

/// <summary>
/// Hasta qué byte del transcript de una sesión de herdr ya se reenvió a su tema, y el tramo que reporta una
/// delegación (ClaimFrom/ClaimTo) para no reenviarlo dos veces. La sesión se identifica por su terminal.
/// </summary>
[Table("herdr_transcript_marks", Schema = "api")]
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
