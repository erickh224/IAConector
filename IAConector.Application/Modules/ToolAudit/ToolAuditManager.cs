using IAConector.Application.Modules.ToolAudit.Dtos;
using IAConector.Domain.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.ToolAudit;

internal class ToolAuditManager : IToolAuditManager {

    private const int _maxSummaryChars = 4000;

    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ToolAuditManager> _logger;

    public ToolAuditManager(IUnitOfWork unitOfWork, ILogger<ToolAuditManager> logger) {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task RecordAsync(ToolExecutionAuditEntry entry, CancellationToken cancellationToken = default) {
        try {
            var audit = new ToolExecutionAudit {
                Id = Guid.NewGuid(),
                Channel = Truncate(entry.Channel, 40)!,
                ConversationId = Truncate(entry.ConversationId, 120)!,
                SenderId = Truncate(entry.SenderId, 120)!,
                ToolName = Truncate(entry.ToolName, 200)!,
                ArgumentsSummary = Truncate(entry.ArgumentsSummary, _maxSummaryChars),
                PolicyDecision = Truncate(entry.PolicyDecision, 20)!,
                Outcome = Truncate(entry.Outcome, 20)!,
                IsError = entry.IsError,
                ResultSummary = Truncate(entry.ResultSummary, _maxSummaryChars),
                CreatedAt = DateTime.UtcNow
            };

            await _unitOfWork.Repository<ToolExecutionAudit>().AddAsync(audit, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        } catch(Exception ex) {
            // La auditoría es un "nice to have" respecto de la tool call en sí: perder un registro
            // no debería tumbar una ejecución que ya funcionó (o ya falló por su propia cuenta).
            _logger.LogError(ex, "No se pudo guardar la auditoría de la tool '{Tool}'.", entry.ToolName);
        }
    }

    private static string? Truncate(string? value, int maxLength) {
        if(value == null) {
            return null;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
