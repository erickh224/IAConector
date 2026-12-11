namespace IAConector.Abstractions.Chat;

/// <summary>
/// Mensaje de progreso editable durante un turno largo (más allá del "escribiendo…" de
/// <see cref="IChatTypingIndicator"/>, que Telegram expira a los 5s). No todos los canales lo
/// soportan: resolver por <see cref="Channel"/> y tratar la ausencia como no-op.
/// </summary>
public interface IChatProgressReporter {
    ChatChannel Channel { get; }

    /// <summary>Manda el mensaje inicial. Devuelve un handle opaco para editarlo después, o null si no se pudo mandar.</summary>
    Task<string?> StartAsync(string conversationId, string text, CancellationToken cancellationToken = default);

    /// <summary>Reemplaza el texto de un mensaje ya enviado con <see cref="StartAsync"/>.</summary>
    Task UpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default);

    /// <summary>Como <see cref="StartAsync"/>, pero cosmético: si el canal no tiene turno libre ya, no espera y devuelve null.</summary>
    Task<string?> TryStartAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
        return StartAsync(conversationId, text, cancellationToken);
    }

    /// <summary>Como <see cref="UpdateAsync"/>, pero cosmético: si el canal no tiene turno libre ya, no espera y devuelve false.</summary>
    async Task<bool> TryUpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
        await UpdateAsync(conversationId, messageHandle, text, cancellationToken);
        return true;
    }
}
