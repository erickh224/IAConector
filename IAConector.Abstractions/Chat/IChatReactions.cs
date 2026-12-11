namespace IAConector.Abstractions.Chat;

/// <summary>
/// Reacción con un emoji sobre un mensaje recibido: un acuse que no gasta el cupo de mensajes del grupo, en vez de
/// mandar "Enviado.". Cosmético: false si el canal no la pudo poner, nunca una excepción por eso.
/// </summary>
public interface IChatReactions {
    ChatChannel Channel { get; }

    /// <summary>Reemplaza la reacción del bot sobre el mensaje. Un emoji vacío la quita.</summary>
    Task<bool> ReactAsync(string conversationId, string messageId, string emoji, CancellationToken cancellationToken = default);
}

/// <summary>Emojis de reacción que Telegram acepta sin estar en la lista personalizada del grupo.</summary>
public static class ChatReactionEmojis {
    public const string Seen = "👀";
    public const string Done = "👍";

    /// <summary>Recibido y en cola: el agente está ocupado o esperando un permiso, y se le entrega apenas se libere.</summary>
    public const string Queued = "🫡";
}
