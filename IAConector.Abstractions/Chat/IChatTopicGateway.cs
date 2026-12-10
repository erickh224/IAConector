namespace IAConector.Abstractions.Chat;

/// <summary>
/// Administra los temas de un chat que los tiene (hoy, el grupo de temas de Telegram). Cerrar no borra:
/// el historial del tema queda y se puede reabrir. Borrar es definitivo. Operar sobre un tema en el estado
/// que ya tiene no es error; operar (o enviar) sobre uno que ya no existe lanza <see cref="ChatTopicNotFoundException"/>.
/// </summary>
public interface IChatTopicGateway {
    ChatChannel Channel { get; }

    /// <summary>Crea el tema y devuelve su id.</summary>
    Task<long> CreateTopicAsync(string chatId, string name, CancellationToken cancellationToken = default);

    Task RenameTopicAsync(ChatAddress topic, string name, CancellationToken cancellationToken = default);

    Task CloseTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    Task ReopenTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    /// <summary>Borra el tema con todo su historial.</summary>
    Task DeleteTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    /// <summary>Íconos que el chat admite para sus temas: emoji → id del ícono.</summary>
    Task<IReadOnlyDictionary<string, string>> GetTopicIconsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Cambia el ícono del tema. Es cosmético: devuelve false si se dejó para después para no gastar el cupo de
    /// mensajes del chat.
    /// </summary>
    Task<bool> SetTopicIconAsync(ChatAddress topic, string iconId, CancellationToken cancellationToken = default);
}

/// <summary>El tema ya no existe (alguien lo borró a mano).</summary>
public sealed class ChatTopicNotFoundException : Exception {
    public ChatTopicNotFoundException(string message) : base(message) {
    }
}
