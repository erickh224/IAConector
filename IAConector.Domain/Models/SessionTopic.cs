using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// Tema del grupo de temas de Telegram que corresponde a una sesión de herdr. La identidad es el terminal_id
/// (herdr recicla los pane_id); PaneId es dónde está la sesión ahora. Nunca su número del radar, que cambia al
/// abrir o cerrar otras. State es el nombre de SessionTopicState: Open, Closed, DeletedByUser o Silenced.
/// </summary>
[Table("session_topics", Schema = "api")]
public class SessionTopic : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(60)]
    public string ChatId { get; set; } = null!;

    [MaxLength(60)]
    public string PaneId { get; set; } = null!;

    [MaxLength(60)]
    public string? TerminalId { get; set; }

    public long ThreadId { get; set; }

    [MaxLength(128)]
    public string Name { get; set; } = null!;

    [MaxLength(20)]
    public string State { get; set; } = "Open";

    public bool RecreatedAfterDeletion { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
