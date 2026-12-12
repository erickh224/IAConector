using System.Text.Json;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// Decorador de la Bot API: lo que publica en un chat espera su turno en <see cref="TelegramRateLimiter"/> y, si
/// Telegram igual responde 429, espera el retry_after que indica y reintenta. Los efectos cosméticos
/// ("escribiendo…", apagar el cargando de un botón) no esperan ni reintentan: ante un 429 se descartan.
/// Long polling y descargas pasan directo.
/// </summary>
public sealed class RateLimitedTelegramBotApi : ITelegramBotApi {

    private readonly ITelegramBotApi _inner;
    private readonly TelegramRateLimiter _limiter;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RateLimitedTelegramBotApi> _logger;

    public RateLimitedTelegramBotApi(
        ITelegramBotApi inner,
        TelegramRateLimiter limiter,
        IOptionsMonitor<TelegramOptions> options,
        TimeProvider timeProvider,
        ILogger<RateLimitedTelegramBotApi> logger) {
        _inner = inner;
        _limiter = limiter;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool IsConfigured => _inner.IsConfigured;

    public Task DeleteWebhookAsync(CancellationToken cancellationToken = default) {
        return _inner.DeleteWebhookAsync(cancellationToken);
    }

    public Task<IReadOnlyList<JsonElement>> GetUpdatesAsync(long offset, int timeoutSeconds, CancellationToken cancellationToken = default) {
        return _inner.GetUpdatesAsync(offset, timeoutSeconds, cancellationToken);
    }

    public Task<(byte[] Content, string? FilePath)> DownloadFileAsync(string fileId, CancellationToken cancellationToken = default) {
        return _inner.DownloadFileAsync(fileId, cancellationToken);
    }

    public Task SendChatActionAsync(string chatId, long? messageThreadId, string action, CancellationToken cancellationToken = default) {
        return BestEffortAsync(() => _inner.SendChatActionAsync(chatId, messageThreadId, action, cancellationToken));
    }

    public async Task<bool> SetMessageReactionAsync(string chatId, long messageId, string? emoji, CancellationToken cancellationToken = default) {
        try {
            return await _inner.SetMessageReactionAsync(chatId, messageId, emoji, cancellationToken);
        } catch(TelegramRateLimitedException ex) {
            _logger.LogDebug(ex, "Telegram con 429 al poner una reacción; se descarta.");
            return false;
        }
    }

    public Task AnswerCallbackQueryAsync(string callbackQueryId, string? text = null, CancellationToken cancellationToken = default) {
        return BestEffortAsync(() => _inner.AnswerCallbackQueryAsync(callbackQueryId, text, cancellationToken));
    }

    public Task<long> SendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendEditableTextAsync(chatId, messageThreadId, text, cancellationToken), cancellationToken);
    }

    public Task EditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "editMessageText", () => _inner.EditMessageTextAsync(chatId, messageId, text, cancellationToken), cancellationToken);
    }

    public async Task<long?> TrySendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default) {
        return await SpareAsync<long?>(chatId, "sendMessage", async () => await _inner.SendEditableTextAsync(chatId, messageThreadId, text, cancellationToken), null);
    }

    public Task<bool> TryEditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default) {
        return SpareAsync(chatId, "editMessageText", () => _inner.TryEditMessageTextAsync(chatId, messageId, text, cancellationToken), false);
    }

    public Task EditMessageTextWithButtonsAsync(string chatId, long messageId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "editMessageText", () => _inner.EditMessageTextWithButtonsAsync(chatId, messageId, text, buttons, cancellationToken), cancellationToken);
    }

    public Task SendForceReplyAsync(string chatId, long? messageThreadId, string text, string placeholder, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendForceReplyAsync(chatId, messageThreadId, text, placeholder, cancellationToken), cancellationToken);
    }

    public Task SendTextWithButtonsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendTextWithButtonsAsync(chatId, messageThreadId, text, buttons, cancellationToken), cancellationToken);
    }

    public Task SendTextWithButtonRowsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendTextWithButtonRowsAsync(chatId, messageThreadId, text, buttons, cancellationToken), cancellationToken);
    }

    public Task SendFormattedTextWithButtonRowsAsync(string chatId, long? messageThreadId, string html, string plainFallback, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendFormattedTextWithButtonRowsAsync(chatId, messageThreadId, html, plainFallback, buttons, cancellationToken), cancellationToken);
    }

    public Task SendFormattedTextAsync(string chatId, long? messageThreadId, string html, string plainFallback, string? replyToMessageId, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendFormattedTextAsync(chatId, messageThreadId, html, plainFallback, replyToMessageId, cancellationToken), cancellationToken);
    }

    public Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendFormattedTextAsync(chatId, messageThreadId, html, plainFallback, replyToMessageId, disableNotification, cancellationToken), cancellationToken);
    }

    public Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        IReadOnlyList<IReadOnlyList<TelegramInlineButton>> keyboard,
        CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendFormattedTextAsync(chatId, messageThreadId, html, plainFallback, replyToMessageId, disableNotification, keyboard, cancellationToken), cancellationToken);
    }

    public Task SendTextAsync(string chatId, long? messageThreadId, string text, string? replyToMessageId, string? parseMode = null, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendTextAsync(chatId, messageThreadId, text, replyToMessageId, parseMode, cancellationToken), cancellationToken);
    }

    public Task SendDocumentAsync(string chatId, long? messageThreadId, string fileName, byte[] content, string? caption, string? replyToMessageId, string? mimeType, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendDocument", () => _inner.SendDocumentAsync(chatId, messageThreadId, fileName, content, caption, replyToMessageId, mimeType, cancellationToken), cancellationToken);
    }

    public Task SendDocumentAsync(string chatId, long? messageThreadId, TelegramUpload document, bool disableNotification, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendDocument", () => _inner.SendDocumentAsync(chatId, messageThreadId, document, disableNotification, cancellationToken), cancellationToken);
    }

    public Task SendPhotoAsync(string chatId, long? messageThreadId, TelegramUpload photo, bool disableNotification, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendPhoto", () => _inner.SendPhotoAsync(chatId, messageThreadId, photo, disableNotification, cancellationToken), cancellationToken);
    }

    /// <summary>Cada foto del álbum cuenta como un mensaje para el tope del grupo, así que reserva un turno por foto.</summary>
    public async Task SendMediaGroupAsync(string chatId, long? messageThreadId, IReadOnlyList<TelegramUpload> photos, bool disableNotification, CancellationToken cancellationToken = default) {
        for(var extra = 1; extra < photos.Count; extra++) {
            await _limiter.WaitAsync(chatId, cancellationToken);
        }

        await InTurnAsync(chatId, "sendMediaGroup", () => _inner.SendMediaGroupAsync(chatId, messageThreadId, photos, disableNotification, cancellationToken), cancellationToken);
    }

    public Task<long> CreateForumTopicAsync(string chatId, string name, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "createForumTopic", () => _inner.CreateForumTopicAsync(chatId, name, cancellationToken), cancellationToken);
    }

    public Task EditForumTopicAsync(string chatId, long messageThreadId, string name, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "editForumTopic", () => _inner.EditForumTopicAsync(chatId, messageThreadId, name, cancellationToken), cancellationToken);
    }

    public Task CloseForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "closeForumTopic", () => _inner.CloseForumTopicAsync(chatId, messageThreadId, cancellationToken), cancellationToken);
    }

    public Task ReopenForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "reopenForumTopic", () => _inner.ReopenForumTopicAsync(chatId, messageThreadId, cancellationToken), cancellationToken);
    }

    public Task DeleteForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "deleteForumTopic", () => _inner.DeleteForumTopicAsync(chatId, messageThreadId, cancellationToken), cancellationToken);
    }

    public Task SendTextWithKeyboardAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<IReadOnlyList<TelegramInlineButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default) {
        return InTurnAsync(chatId, "sendMessage", () => _inner.SendTextWithKeyboardAsync(chatId, messageThreadId, text, rows, replyToMessageId, cancellationToken), cancellationToken);
    }

    public Task SetMyCommandsAsync(IReadOnlyList<TelegramBotCommand> commands, string? chatId, CancellationToken cancellationToken = default) {
        return _inner.SetMyCommandsAsync(commands, chatId, cancellationToken);
    }

    public Task<IReadOnlyList<(string Emoji, string CustomEmojiId)>> GetForumTopicIconStickersAsync(CancellationToken cancellationToken = default) {
        return _inner.GetForumTopicIconStickersAsync(cancellationToken);
    }

    public Task<bool> EditForumTopicIconAsync(string chatId, long messageThreadId, string customEmojiId, CancellationToken cancellationToken = default) {
        return SpareAsync(chatId, "editForumTopic", () => _inner.EditForumTopicIconAsync(chatId, messageThreadId, customEmojiId, cancellationToken), false);
    }

    /// <summary>Cosmético: sale solo si hay un turno de sobra en el momento y, ante un 429, se deja para después sin esperar.</summary>
    private async Task<T> SpareAsync<T>(string chatId, string method, Func<Task<T>> call, T skipped) {
        if(!_limiter.TryReserveSpare(chatId, _timeProvider.GetUtcNow())) {
            return skipped;
        }

        try {
            return await call();
        } catch(TelegramRateLimitedException ex) {
            _limiter.HoldSpare(chatId, _timeProvider.GetUtcNow() + ex.RetryAfter);
            _logger.LogDebug(ex, "Telegram {Method} con 429 en una llamada cosmética; se deja para después.", method);
            return skipped;
        }
    }

    private async Task InTurnAsync(string chatId, string method, Func<Task> call, CancellationToken cancellationToken) {
        await InTurnAsync(chatId, method, async () => {
            await call();
            return true;
        }, cancellationToken);
    }

    private async Task<T> InTurnAsync<T>(string chatId, string method, Func<Task<T>> call, CancellationToken cancellationToken) {
        var options = _options.CurrentValue;
        var maxRetries = Math.Max(0, options.MaxRateLimitRetries);
        var maxWait = TimeSpan.FromSeconds(Math.Max(1, options.MaxRateLimitWaitSeconds));
        for(var attempt = 0; ; attempt++) {
            await _limiter.WaitAsync(chatId, cancellationToken);
            try {
                return await call();
            } catch(TelegramRateLimitedException ex) when(attempt < maxRetries && ex.RetryAfter <= maxWait) {
                _logger.LogWarning("Telegram {Method} a {ChatId} con 429; reintento {Attempt}/{Max} en {Seconds}s.",
                    method, chatId, attempt + 1, maxRetries, ex.RetryAfter.TotalSeconds);
                await Task.Delay(ex.RetryAfter, _timeProvider, cancellationToken);
            }
        }
    }

    private async Task BestEffortAsync(Func<Task> call) {
        try {
            await call();
        } catch(TelegramRateLimitedException ex) {
            _logger.LogDebug(ex, "Telegram con 429 en una llamada cosmética; se descarta.");
        }
    }
}
