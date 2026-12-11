namespace IAConector.Abstractions.Chat;

/// <summary>Pide al usuario que escriba un texto: en Telegram, el teléfono abre la respuesta citando el pedido (force_reply).</summary>
public interface IChatTextRequest {
    ChatChannel Channel { get; }

    Task RequestTextAsync(string conversationId, string text, string placeholder, CancellationToken cancellationToken = default);
}
