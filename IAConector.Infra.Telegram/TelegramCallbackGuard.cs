using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public delegate Task<bool> TelegramSenderAccessCheck(InboundChatMessage probe, CancellationToken cancellationToken);

/// <summary>Resultado del filtro: si se rechaza, <see cref="Ack"/> es lo que se le muestra a quien apretó el botón.</summary>
public sealed record TelegramCallbackVerdict(bool Allowed, string? Ack) {
    public static readonly TelegramCallbackVerdict Allow = new(true, null);

    public static TelegramCallbackVerdict Deny(string ack) => new(false, ack);
}

/// <summary>
/// Un solo filtro para todos los botones, antes de que cada handler haga sus propios chequeos: el prefijo tiene que
/// ser uno conocido, el botón tiene que estar en el grupo de temas o en el chat privado de quien lo aprieta, y esa
/// persona tiene que pasar el mismo control de acceso que un mensaje (lista blanca, bloqueo, rol). Así un prefijo
/// nuevo que olvide su chequeo no queda abierto.
/// </summary>
public sealed class TelegramCallbackGuard {

    public const string UnknownButtonAck = "Botón desconocido.";
    public const string WrongChatAck = "Este botón no se puede usar en este chat.";
    public const string NotAllowedAck = "No tienes permiso para usar este botón.";

    private readonly IReadOnlyCollection<string> _knownPrefixes;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly TelegramSenderAccessCheck _isSenderAllowed;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    public TelegramCallbackGuard(
        IReadOnlyCollection<string> knownPrefixes,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        TelegramSenderAccessCheck isSenderAllowed,
        TimeProvider timeProvider,
        ILogger logger) {
        _knownPrefixes = knownPrefixes;
        _forumOptions = forumOptions;
        _isSenderAllowed = isSenderAllowed;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<TelegramCallbackVerdict> AuthorizeAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        if(!_knownPrefixes.Any(prefix => callback.Data.StartsWith(prefix, StringComparison.Ordinal))) {
            _logger.LogWarning("Botón con prefijo desconocido rechazado: {Data} de {FromId}.", callback.Data, callback.FromId);
            return TelegramCallbackVerdict.Deny(UnknownButtonAck);
        }

        if(!IsAllowedChat(callback)) {
            _logger.LogWarning("Botón {Data} de {FromId} rechazado: el chat {ChatId} no es el grupo de temas ni su chat privado.", callback.Data, callback.FromId, callback.ChatId);
            return TelegramCallbackVerdict.Deny(WrongChatAck);
        }

        if(!await _isSenderAllowed(ToAccessProbe(callback), cancellationToken)) {
            _logger.LogWarning("Botón {Data} rechazado: {FromId} no tiene acceso.", callback.Data, callback.FromId);
            return TelegramCallbackVerdict.Deny(NotAllowedAck);
        }

        return TelegramCallbackVerdict.Allow;
    }

    /// <summary>El botón visto como un mensaje de quien lo apretó, en el chat y tema donde estaba, para pasarlo por el control de acceso.</summary>
    public InboundChatMessage ToAccessProbe(TelegramCallbackQuery callback) {
        return new InboundChatMessage {
            MessageId = $"callback:{callback.Id}",
            Channel = ChatChannel.Telegram,
            ConversationId = callback.Address.ToString(),
            ThreadId = callback.ThreadId,
            Sender = new ChatUser { Id = callback.FromId },
            IsBotMentioned = true,
            IsGroupConversation = !IsPrivateChatOf(callback),
            ReceivedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };
    }

    private bool IsAllowedChat(TelegramCallbackQuery callback) {
        return IsPrivateChatOf(callback) || _forumOptions.CurrentValue.IsForumChat(callback.ChatId);
    }

    private static bool IsPrivateChatOf(TelegramCallbackQuery callback) {
        return string.Equals(callback.ChatId, callback.FromId, StringComparison.Ordinal);
    }
}
