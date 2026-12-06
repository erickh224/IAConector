using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// "Modo agente" prendido/apagado por conversación: cuando está prendido, cada mensaje se manda
/// directo a Claude Code local en vez de a la API rápida — con lo que esa instancia tenga
/// configurado (MCP de Gmail, Linear, lo que sea), no lo que declara IAConector.
/// </summary>
[Table("agent_mode_states", Schema = "api")]
public class AgentModeState : IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    public bool Enabled { get; set; }

    /// <summary>session_id de Claude Code para <c>--resume</c> — se pierde si cambia el directorio de trabajo.</summary>
    public string? ClaudeSessionId { get; set; }

    public DateTime? LastActivityAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
