namespace Maxxa.Shared.Abstractions.Chat;

/// <summary>
/// Administra los temas de un chat que los tiene (hoy, el grupo de temas de Telegram). Cerrar no borra:
/// el historial del tema queda y se puede reabrir. Operar sobre un tema en el estado que ya tiene no es error.
/// </summary>
public interface IChatTopicGateway {
    ChatChannel Channel { get; }

    /// <summary>Crea el tema y devuelve su id.</summary>
    Task<long> CreateTopicAsync(string chatId, string name, CancellationToken cancellationToken = default);

    Task RenameTopicAsync(ChatAddress topic, string name, CancellationToken cancellationToken = default);

    Task CloseTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    Task ReopenTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);
}

/// <summary>El tema ya no existe (alguien lo borró a mano).</summary>
public sealed class ChatTopicNotFoundException : Exception {
    public ChatTopicNotFoundException(string message) : base(message) {
    }
}
