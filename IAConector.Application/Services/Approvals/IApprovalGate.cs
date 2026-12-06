namespace IAConector.Application.Services.Approvals;

public enum ApprovalDecision {
    Approved,
    Rejected,
    TimedOut,

    /// <summary>El canal no tiene forma de pedir aprobación (ej. no implementa <c>IChatApprovalPrompt</c>) — se trata como rechazo.</summary>
    Unavailable
}

/// <summary>
/// Flujo de "ask" de la política de permisos: manda los botones y bloquea la ejecución de la tool
/// hasta que llega la decisión (o vence el timeout). El estado vive en memoria — un reinicio del
/// proceso pierde los pedidos pendientes, aceptable para una instancia única de desarrollo.
/// </summary>
public interface IApprovalGate {
    Task<ApprovalDecision> RequestApprovalAsync(string channel, string conversationId, string toolName, string argumentsSummary, string? requesterId = null, CancellationToken cancellationToken = default);

    /// <summary>Resuelve un pedido pendiente (llamado desde el callback_query del botón). False si ya no existía (vencido o duplicado).</summary>
    bool TryResolve(Guid approvalId, bool approved, string? fromUserId = null);
}
