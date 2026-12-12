using System.Globalization;

namespace IAConector.Abstractions.Chat;

/// <summary>
/// Destino de un mensaje: el chat y, si lo hay, el tema (hilo) dentro de él. Viaja por los puertos como
/// el string <c>ConversationId</c>: "-100123" para el chat y "-100123:45" para el tema 45. Así cada tema es
/// una conversación aparte (historial, /agente, aprobaciones y tareas) sin que los puertos cambien, y los
/// canales sin temas (WhatsApp, Google Chat) siguen usando su id tal cual. Solo lo decodifica quien tiene
/// temas: hoy, el conector de Telegram y la lógica del grupo de temas.
/// </summary>
public readonly record struct ChatAddress {

    private const char _separator = ':';

    public ChatAddress(string chatId, long? threadId = null) {
        if(string.IsNullOrWhiteSpace(chatId)) {
            throw new ArgumentException("El chat_id no puede estar vacío.", nameof(chatId));
        }

        if(threadId is <= 0) {
            throw new ArgumentOutOfRangeException(nameof(threadId), threadId, "El id del tema tiene que ser positivo.");
        }

        ChatId = chatId.Trim();
        ThreadId = threadId;
    }

    public string ChatId { get; }

    public long? ThreadId { get; }

    public bool IsThread => ThreadId != null;

    /// <summary>La conversación contenedora: el chat sin tema.</summary>
    public ChatAddress Chat => new(ChatId);

    public static ChatAddress Parse(string conversationId) {
        if(string.IsNullOrWhiteSpace(conversationId)) {
            throw new FormatException("La conversación está vacía.");
        }

        var value = conversationId.Trim();
        var separator = value.LastIndexOf(_separator);
        if(separator > 0
            && long.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var threadId)
            && threadId > 0) {
            return new ChatAddress(value[..separator], threadId);
        }

        return new ChatAddress(value);
    }

    public override string ToString() {
        return ThreadId is { } threadId
            ? $"{ChatId}{_separator}{threadId.ToString(CultureInfo.InvariantCulture)}"
            : ChatId;
    }
}
