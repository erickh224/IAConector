namespace Maxxa.Shared.Abstractions.Chat;

/// <summary>
/// Aviso de "está escribiendo…" mientras el asistente procesa un turno largo.
/// No todos los canales lo soportan (WhatsApp/Google Chat no tienen un equivalente simple):
/// resolver por <see cref="Channel"/> y tratar la ausencia de implementación como no-op.
/// </summary>
public interface IChatTypingIndicator {
    ChatChannel Channel { get; }

    /// <summary>Envía el indicador una vez. Quien lo use debe repetirlo mientras dure el procesamiento.</summary>
    Task SendTypingAsync(string conversationId, CancellationToken cancellationToken = default);
}
