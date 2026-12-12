using IAConector.Application.Modules.ToolAudit.Dtos;

namespace IAConector.Application.Modules.ToolAudit;

public interface IToolAuditManager {
    Task RecordAsync(ToolExecutionAuditEntry entry, CancellationToken cancellationToken = default);
}
