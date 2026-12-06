namespace Maxxa.Shared.Abstractions.Chat;

/// <summary>
/// Botones inline (Permitir/Rechazar) para una tool call que la política marcó como "ask". No todos
/// los canales lo soportan (hoy sólo Telegram) — la ausencia se resuelve como "no se puede pedir
/// aprobación acá" y el gate rechaza por defecto, nunca como permiso silencioso.
/// </summary>
public interface IChatApprovalPrompt {
    ChatChannel Channel { get; }

    /// <summary>Manda el mensaje con los botones. <paramref name="approvalId"/> viaja en el callback_data.</summary>
    Task SendAsync(string conversationId, Guid approvalId, string toolName, string argumentsSummary, CancellationToken cancellationToken = default);
}
