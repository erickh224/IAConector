using System.Text.Json;

namespace IAConector.Infra.Telegram;

public interface ITelegramBotApi {
    bool IsConfigured { get; }

    Task DeleteWebhookAsync(CancellationToken cancellationToken = default);

    Task<TelegramBotUser> GetMeAsync(CancellationToken cancellationToken = default);

    Task<TelegramChatDetails> GetChatAsync(string chatId, CancellationToken cancellationToken = default);

    Task<TelegramChatMemberDetails> GetChatMemberAsync(string chatId, long userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<JsonElement>> GetUpdatesAsync(long offset, int timeoutSeconds, CancellationToken cancellationToken = default);

    Task SendChatActionAsync(string chatId, long? messageThreadId, string action, CancellationToken cancellationToken = default);

    Task<bool> SetMessageReactionAsync(string chatId, long messageId, string? emoji, CancellationToken cancellationToken = default);

    Task<long> SendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default);

    Task EditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default);

    Task<long?> TrySendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default);

    Task<bool> TryEditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default);

    Task EditMessageTextWithButtonsAsync(string chatId, long messageId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendForceReplyAsync(string chatId, long? messageThreadId, string text, string placeholder, CancellationToken cancellationToken = default);

    Task SendTextWithButtonsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendTextWithButtonRowsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendTextWithKeyboardAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<IReadOnlyList<TelegramInlineButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default);

    Task SetMyCommandsAsync(IReadOnlyList<TelegramBotCommand> commands, string? chatId, CancellationToken cancellationToken = default);

    Task AnswerCallbackQueryAsync(string callbackQueryId, string? text = null, CancellationToken cancellationToken = default);

    Task SendFormattedTextWithButtonRowsAsync(string chatId, long? messageThreadId, string html, string plainFallback, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default);

    Task SendFormattedTextAsync(string chatId, long? messageThreadId, string html, string plainFallback, string? replyToMessageId, CancellationToken cancellationToken = default);

    Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        CancellationToken cancellationToken = default);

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

    Task SendMediaGroupAsync(string chatId, long? messageThreadId, IReadOnlyList<TelegramUpload> photos, bool disableNotification, CancellationToken cancellationToken = default);

    Task<(byte[] Content, string? FilePath)> DownloadFileAsync(string fileId, CancellationToken cancellationToken = default);

    Task<long> CreateForumTopicAsync(string chatId, string name, CancellationToken cancellationToken = default);

    Task EditForumTopicAsync(string chatId, long messageThreadId, string name, CancellationToken cancellationToken = default);

    Task CloseForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task ReopenForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task DeleteForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<(string Emoji, string CustomEmojiId)>> GetForumTopicIconStickersAsync(CancellationToken cancellationToken = default);

    Task<bool> EditForumTopicIconAsync(string chatId, long messageThreadId, string customEmojiId, CancellationToken cancellationToken = default);
}

public sealed record TelegramBotUser(long Id, string? Username, string? FirstName = null);

public sealed record TelegramChatDetails(long Id, string Type, string? Title, bool IsForum, long? MigratedToChatId);

public sealed record TelegramChatMemberDetails(string Status, bool CanManageTopics, bool CanDeleteMessages);

public sealed record TelegramUpload(string FileName, byte[] Content, string? MimeType, string? Caption = null);

public sealed class TelegramRateLimitedException : InvalidOperationException {
    public TelegramRateLimitedException(string method, TimeSpan retryAfter, string body)
        : base($"Telegram {method} rate limited (429), retry after {retryAfter.TotalSeconds:0}s: {body}") {
        RetryAfter = retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}
