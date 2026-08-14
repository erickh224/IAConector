using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("data_log", Schema = "api")]
public class DataLog {
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    [MaxLength(500, ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? TraceIdentifier { get; set; }

    [MaxLength(500, ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? Title { get; set; }

    [MaxLength(ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? Message { get; set; }

    [MaxLength(ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? InnerException { get; set; }

    [MaxLength(ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? StackTrace { get; set; }

    [MaxLength(ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string? Source { get; set; }

    [Required(ErrorMessage = ToolMessages.StaticDataAnnotations.Required)]
    [MaxLength(100, ErrorMessage = ToolMessages.StaticDataAnnotations.MaxLength)]
    public string Entity { get; set; } = string.Empty;

    [Required(ErrorMessage = ToolMessages.StaticDataAnnotations.Required)]

    public DateTime DateOccurrence { get; set; }
}