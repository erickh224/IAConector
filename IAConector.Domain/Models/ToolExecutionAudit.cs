using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// Registro persistido de cada tool call que pasó por <c>ExecuteGatedToolAsync</c> — no sólo las
/// que pidieron aprobación. Sin esto, preguntar por botón no tenía mucho sentido: nadie podía
/// revisar después qué se pidió, quién decidió, o qué pasó.
/// </summary>
[Table("tool_execution_audits", Schema = "api")]
public class ToolExecutionAudit : IHasCreationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = null!;

    [MaxLength(120)]
    public string ConversationId { get; set; } = null!;

    [MaxLength(120)]
    public string SenderId { get; set; } = null!;

    [MaxLength(200)]
    public string ToolName { get; set; } = null!;

    /// <summary>Argumentos ya resumidos/truncados — nunca el JSON crudo completo si es enorme.</summary>
    public string? ArgumentsSummary { get; set; }

    /// <summary>allow | ask | deny — lo que dijo <c>IToolPolicyManager</c> antes de ejecutar.</summary>
    [MaxLength(20)]
    public string PolicyDecision { get; set; } = null!;

    /// <summary>allowed | denied | approved | rejected | timed_out | unavailable.</summary>
    [MaxLength(20)]
    public string Outcome { get; set; } = null!;

    public bool IsError { get; set; }

    /// <summary>Resultado (o mensaje de error) truncado — para poder ver qué pasó sin guardar logs completos.</summary>
    public string? ResultSummary { get; set; }

    public DateTime CreatedAt { get; set; }
}
