using IAConector.Application.Modules.ToolAudit.Dtos;

namespace IAConector.Application.Modules.ToolAudit;

public interface IToolAuditManager {
    /// <summary>Best-effort: un fallo al auditar no debe tumbar la tool call que sí funcionó.</summary>
    Task RecordAsync(ToolExecutionAuditEntry entry, CancellationToken cancellationToken = default);
}
