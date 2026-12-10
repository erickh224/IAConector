using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// Tema del grupo de temas de Telegram que corresponde a una sesión de herdr. La clave es el pane_id de la
/// sesión, nunca su número del radar (cambia al abrir o cerrar otras). Cuando la sesión se cierra, el tema
/// se cierra (no se borra) y se reabre si el pane vuelve.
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

    public long ThreadId { get; set; }

    [MaxLength(128)]
    public string Name { get; set; } = null!;

    public bool IsOpen { get; set; } = true;

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
