using System.Text.Json;

namespace IAConector.Infra.Telegram;

/// <summary>Bot API de Telegram. <see cref="TelegramBotApi"/> la llama; <see cref="RateLimitedTelegramBotApi"/> la decora con límite de frecuencia y reintento ante 429.</summary>
public interface ITelegramBotApi {
    bool IsConfigured { get; }

    Task DeleteWebhookAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<JsonElement>> GetUpdatesAsync(long offset, int timeoutSeconds, CancellationToken cancellationToken = default);

    Task SendChatActionAsync(string chatId, long? messageThreadId, string action, CancellationToken cancellationToken = default);

    /// <summary>Pone (o con un emoji vacío, quita) la reacción del bot sobre un mensaje. False si Telegram no la aceptó.</summary>
    Task<bool> SetMessageReactionAsync(string chatId, long messageId, string? emoji, CancellationToken cancellationToken = default);

    Task<long> SendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default);

    Task EditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default);

    /// <summary>Cosmético como <see cref="EditForumTopicIconAsync"/>: manda el mensaje solo si hay un turno de sobra en el momento. Null si se dejó para después.</summary>
    Task<long?> TrySendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default);

    /// <summary>Cosmético como <see cref="EditForumTopicIconAsync"/>: edita solo si hay un turno de sobra en el momento. False si se dejó para después.</summary>
    Task<bool> TryEditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default);

    /// <summary>Como <see cref="EditMessageTextAsync"/>, y deja estos botones, uno por fila, en vez de los que tenía.</summary>
    Task EditMessageTextWithButtonsAsync(string chatId, long messageId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    /// <summary>Mensaje que abre en el teléfono la respuesta citándolo (force_reply), con <paramref name="placeholder"/> en el campo.</summary>
    Task SendForceReplyAsync(string chatId, long? messageThreadId, string text, string placeholder, CancellationToken cancellationToken = default);

    Task SendTextWithButtonsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendTextWithButtonRowsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    /// <summary>Mensaje con un teclado inline de varias filas; los botones pueden ser de callback o de enlace.</summary>
    Task SendTextWithKeyboardAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<IReadOnlyList<TelegramInlineButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default);

    /// <summary>Publica el menú «/» del bot: para todos los chats si <paramref name="chatId"/> es null, o solo para ese chat.</summary>
    Task SetMyCommandsAsync(IReadOnlyList<TelegramBotCommand> commands, string? chatId, CancellationToken cancellationToken = default);

    Task AnswerCallbackQueryAsync(string callbackQueryId, string? text = null, CancellationToken cancellationToken = default);

    Task SendFormattedTextWithButtonRowsAsync(string chatId, long? messageThreadId, string html, string plainFallback, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendFormattedTextAsync(string chatId, long? messageThreadId, string html, string plainFallback, string? replyToMessageId, CancellationToken cancellationToken = default);

    /// <summary>Como el anterior; con <paramref name="disableNotification"/> el mensaje llega sin sonido.</summary>
    Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        CancellationToken cancellationToken = default);

    /// <summary>Como el anterior, con un teclado inline debajo; sin filas, sin teclado.</summary>
    Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        IReadOnlyList<IReadOnlyList<TelegramInlineButton>> keyboard,
        CancellationToken cancellationToken = default);

    Task SendTextAsync(string chatId, long? messageThreadId, string text, string? replyToMessageId, string? parseMode = null, CancellationToken cancellationToken = default);

    Task SendDocumentAsync(string chatId, long? messageThreadId, string fileName, byte[] content, string? caption, string? replyToMessageId, string? mimeType, CancellationToken cancellationToken = default);

    Task SendDocumentAsync(string chatId, long? messageThreadId, TelegramUpload document, bool disableNotification, CancellationToken cancellationToken = default);

    Task SendPhotoAsync(string chatId, long? messageThreadId, TelegramUpload photo, bool disableNotification, CancellationToken cancellationToken = default);

    /// <summary>De 2 a 10 fotos en un solo álbum.</summary>
    Task SendMediaGroupAsync(string chatId, long? messageThreadId, IReadOnlyList<TelegramUpload> photos, bool disableNotification, CancellationToken cancellationToken = default);

    Task<(byte[] Content, string? FilePath)> DownloadFileAsync(string fileId, CancellationToken cancellationToken = default);

    Task<long> CreateForumTopicAsync(string chatId, string name, CancellationToken cancellationToken = default);

    Task EditForumTopicAsync(string chatId, long messageThreadId, string name, CancellationToken cancellationToken = default);

    Task CloseForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task ReopenForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task DeleteForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<(string Emoji, string CustomEmojiId)>> GetForumTopicIconStickersAsync(CancellationToken cancellationToken = default);

    /// <summary>Cambia solo el ícono del tema. False: se dejó para después por el límite de frecuencia del grupo.</summary>
    Task<bool> EditForumTopicIconAsync(string chatId, long messageThreadId, string customEmojiId, CancellationToken cancellationToken = default);
}

public sealed record TelegramUpload(string FileName, byte[] Content, string? MimeType, string? Caption = null);

/// <summary>Telegram respondió 429: hay que esperar <see cref="RetryAfter"/> antes de volver a mandar.</summary>
public sealed class TelegramRateLimitedException : InvalidOperationException {
    public TelegramRateLimitedException(string method, TimeSpan retryAfter, string body)
        : base($"Telegram {method} rate limited (429), retry after {retryAfter.TotalSeconds:0}s: {body}") {
        RetryAfter = retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}
