using System.Text;
using System.Text.Json;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public sealed class TelegramBotApi : ITelegramBotApi {

    private static readonly JsonSerializerOptions _jsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private const string _htmlParseMode = "HTML";
    private const int _maxPlaceholderChars = 64;

    public const long MaxDownloadBytes = 20L * 1024 * 1024;

    public static readonly IReadOnlyList<string> AllowedUpdates = ["message", "callback_query", "my_chat_member"];

    private readonly HttpClient _httpClient;
    private readonly TelegramOptions _options;

    public TelegramBotApi(HttpClient httpClient, IOptions<TelegramOptions> options) {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public bool IsConfigured =>
        _options.Enabled
        && !string.IsNullOrWhiteSpace(_options.BotToken);

    public async Task DeleteWebhookAsync(CancellationToken cancellationToken = default) {
        using var response = await PostAsync("deleteWebhook", new { drop_pending_updates = false }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<TelegramBotUser> GetMeAsync(CancellationToken cancellationToken = default) {
        var result = await CallAsync("getMe", new Dictionary<string, object?>(), cancellationToken);
        return new TelegramBotUser(result.GetProperty("id").GetInt64(), OptionalString(result, "username"), OptionalString(result, "first_name"));
    }

    public async Task<TelegramChatDetails> GetChatAsync(string chatId, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("getChat", new { chat_id = chatId }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if(root.TryGetProperty("parameters", out var parameters) && parameters.TryGetProperty("migrate_to_chat_id", out var migrated) && migrated.TryGetInt64(out var newChatId)) {
            return new TelegramChatDetails(long.Parse(chatId, System.Globalization.CultureInfo.InvariantCulture), "group", null, false, newChatId);
        }

        var chat = ResultOf("getChat", root, body);
        return new TelegramChatDetails(
            chat.GetProperty("id").GetInt64(),
            OptionalString(chat, "type") ?? "unknown",
            OptionalString(chat, "title"),
            chat.TryGetProperty("is_forum", out var forum) && forum.ValueKind == JsonValueKind.True,
            null);
    }

    public async Task<TelegramChatMemberDetails> GetChatMemberAsync(string chatId, long userId, CancellationToken cancellationToken = default) {
        var member = await CallAsync("getChatMember", new { chat_id = chatId, user_id = userId }, cancellationToken);
        var status = OptionalString(member, "status") ?? "unknown";
        var isCreator = status == "creator";
        return new TelegramChatMemberDetails(status, isCreator || IsTrue(member, "can_manage_topics"), isCreator || IsTrue(member, "can_delete_messages"));
    }

    public async Task<IReadOnlyList<JsonElement>> GetUpdatesAsync(long offset, int timeoutSeconds, CancellationToken cancellationToken = default) {
        var payload = new {
            offset,
            timeout = timeoutSeconds,
            allowed_updates = AllowedUpdates
        };

        using var response = await PostAsync("getUpdates", payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body);
        if(!document.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) {
            throw new InvalidOperationException($"Telegram getUpdates failed: {body}");
        }

        if(!document.RootElement.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array) {
            return [];
        }

        return result.EnumerateArray().Select(x => x.Clone()).ToList();
    }

    public async Task SendChatActionAsync(string chatId, long? messageThreadId, string action, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("sendChatAction", Payload(chatId, messageThreadId, ("action", action)), cancellationToken);
    }

    public async Task<bool> SetMessageReactionAsync(string chatId, long messageId, string? emoji, CancellationToken cancellationToken = default) {
        object[] reaction = string.IsNullOrEmpty(emoji) ? [] : [new { type = "emoji", emoji }];
        using var response = await PostAsync("setMessageReaction", new { chat_id = chatId, message_id = messageId, reaction }, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<long> SendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("sendMessage", Payload(chatId, messageThreadId, ("text", text)), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        ThrowIfSendFailed("sendMessage", messageThreadId, response, body);

        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
    }

    public async Task<long?> TrySendEditableTextAsync(string chatId, long? messageThreadId, string text, CancellationToken cancellationToken = default) {
        return await SendEditableTextAsync(chatId, messageThreadId, text, cancellationToken);
    }

    public async Task<bool> TryEditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default) {
        await EditMessageTextAsync(chatId, messageId, text, cancellationToken);
        return true;
    }

    public async Task EditMessageTextAsync(string chatId, long messageId, string text, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("editMessageText", new { chat_id = chatId, message_id = messageId, text }, cancellationToken);
    }

    public async Task EditMessageTextWithButtonsAsync(string chatId, long messageId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        var payload = new {
            chat_id = chatId,
            message_id = messageId,
            text,
            reply_markup = new { inline_keyboard = buttons.Select(b => new[] { new { text = b.Text, callback_data = b.CallbackData } }).ToArray() }
        };
        using var response = await PostAsync("editMessageText", payload, cancellationToken);
    }

    public async Task SendForceReplyAsync(string chatId, long? messageThreadId, string text, string placeholder, CancellationToken cancellationToken = default) {
        var field = placeholder.Length > _maxPlaceholderChars ? placeholder[.._maxPlaceholderChars] : placeholder;
        var payload = Payload(chatId, messageThreadId, ("text", text), ("reply_markup", new { force_reply = true, input_field_placeholder = field }));
        using var response = await PostAsync("sendMessage", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed("sendMessage (pide texto)", messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    public async Task SendTextWithButtonsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        var payload = Payload(chatId, messageThreadId, ("text", text), ("reply_markup", new {
            inline_keyboard = new[] {
                buttons.Select(b => new { text = b.Text, callback_data = b.CallbackData }).ToArray()
            }
        }));

        using var response = await PostAsync("sendMessage", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed("sendMessage (con botones)", messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    public Task SendTextWithButtonRowsAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        return SendWithButtonRowsAsync(chatId, messageThreadId, text, null, buttons, cancellationToken);
    }

    public async Task SendFormattedTextWithButtonRowsAsync(string chatId, long? messageThreadId, string html, string plainFallback, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken = default) {
        try {
            await SendWithButtonRowsAsync(chatId, messageThreadId, html, _htmlParseMode, buttons, cancellationToken);
        } catch(InvalidOperationException ex) when(ex.Message.Contains("can't parse entities", StringComparison.OrdinalIgnoreCase)) {
            await SendWithButtonRowsAsync(chatId, messageThreadId, plainFallback, null, buttons, cancellationToken);
        }
    }

    public async Task SendTextWithKeyboardAsync(string chatId, long? messageThreadId, string text, IReadOnlyList<IReadOnlyList<TelegramInlineButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default) {
        var payload = Payload(chatId, messageThreadId, ("text", text), ("reply_markup", new { inline_keyboard = InlineKeyboard(rows) }));
        if(!string.IsNullOrWhiteSpace(replyToMessageId) && long.TryParse(replyToMessageId, out var replyId)) {
            payload["reply_parameters"] = new { message_id = replyId, allow_sending_without_reply = true };
        }

        using var response = await PostAsync("sendMessage", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed("sendMessage (con teclado)", messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    private static object[][] InlineKeyboard(IReadOnlyList<IReadOnlyList<TelegramInlineButton>> rows) {
        return rows.Where(r => r.Count > 0)
            .Select(r => r.Select(b => b.Url != null ? (object)new { text = b.Text, url = b.Url } : new { text = b.Text, callback_data = b.CallbackData ?? string.Empty }).ToArray())
            .ToArray();
    }

    public async Task SetMyCommandsAsync(IReadOnlyList<TelegramBotCommand> commands, string? chatId, CancellationToken cancellationToken = default) {
        object scope = chatId == null ? new { type = "default" } : new { type = "chat", chat_id = chatId };
        var payload = new { commands = commands.Select(c => new { command = c.Command, description = c.Description }).ToArray(), scope };
        using var response = await PostAsync("setMyCommands", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            throw new InvalidOperationException($"Telegram setMyCommands failed ({(int)response.StatusCode}): {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    private async Task SendWithButtonRowsAsync(string chatId, long? messageThreadId, string text, string? parseMode, IReadOnlyList<(string Text, string CallbackData)> buttons, CancellationToken cancellationToken) {
        var payload = Payload(chatId, messageThreadId, ("text", text), ("reply_markup", new {
            inline_keyboard = buttons.Select(b => new[] { new { text = b.Text, callback_data = b.CallbackData } }).ToArray()
        }));
        if(parseMode != null) {
            payload["parse_mode"] = parseMode;
            payload["link_preview_options"] = new { is_disabled = true };
        }

        using var response = await PostAsync("sendMessage", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed("sendMessage (con botones)", messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    public async Task AnswerCallbackQueryAsync(string callbackQueryId, string? text = null, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("answerCallbackQuery", new { callback_query_id = callbackQueryId, text }, cancellationToken);
    }

    public Task SendFormattedTextAsync(string chatId, long? messageThreadId, string html, string plainFallback, string? replyToMessageId, CancellationToken cancellationToken = default) {
        return SendFormattedTextAsync(chatId, messageThreadId, html, plainFallback, replyToMessageId, false, cancellationToken);
    }

    public Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        CancellationToken cancellationToken = default) {
        return SendFormattedTextAsync(chatId, messageThreadId, html, plainFallback, replyToMessageId, disableNotification, [], cancellationToken);
    }

    public async Task SendFormattedTextAsync(
        string chatId,
        long? messageThreadId,
        string html,
        string plainFallback,
        string? replyToMessageId,
        bool disableNotification,
        IReadOnlyList<IReadOnlyList<TelegramInlineButton>> keyboard,
        CancellationToken cancellationToken = default) {
        try {
            await SendTextAsync(chatId, messageThreadId, html, replyToMessageId, _htmlParseMode, disableNotification, keyboard, cancellationToken);
        } catch(InvalidOperationException ex) when(ex.Message.Contains("can't parse entities", StringComparison.OrdinalIgnoreCase)) {
            await SendTextAsync(chatId, messageThreadId, plainFallback, replyToMessageId, null, disableNotification, keyboard, cancellationToken);
        }
    }

    public Task SendTextAsync(string chatId, long? messageThreadId, string text, string? replyToMessageId, string? parseMode = null, CancellationToken cancellationToken = default) {
        return SendTextAsync(chatId, messageThreadId, text, replyToMessageId, parseMode, false, [], cancellationToken);
    }

    private async Task SendTextAsync(
        string chatId,
        long? messageThreadId,
        string text,
        string? replyToMessageId,
        string? parseMode,
        bool disableNotification,
        IReadOnlyList<IReadOnlyList<TelegramInlineButton>> keyboard,
        CancellationToken cancellationToken) {
        var payload = Payload(chatId, messageThreadId, ("text", text));
        if(keyboard.Any(row => row.Count > 0)) {
            payload["reply_markup"] = new { inline_keyboard = InlineKeyboard(keyboard) };
        }

        if(parseMode != null) {
            payload["parse_mode"] = parseMode;
            payload["link_preview_options"] = new { is_disabled = true };
        }

        if(!string.IsNullOrWhiteSpace(replyToMessageId) && long.TryParse(replyToMessageId, out var replyId)) {
            payload["reply_parameters"] = new { message_id = replyId, allow_sending_without_reply = true };
        }

        if(disableNotification) {
            payload["disable_notification"] = true;
        }

        using var response = await PostAsync("sendMessage", payload, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed("sendMessage", messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    public Task SendDocumentAsync(
        string chatId,
        long? messageThreadId,
        string fileName,
        byte[] content,
        string? caption,
        string? replyToMessageId,
        string? mimeType,
        CancellationToken cancellationToken = default) {
        return UploadAsync("sendDocument", chatId, messageThreadId, UploadFields(caption, replyToMessageId, false), [("document", new TelegramUpload(fileName, content, mimeType))], cancellationToken);
    }

    public Task SendDocumentAsync(string chatId, long? messageThreadId, TelegramUpload document, bool disableNotification, CancellationToken cancellationToken = default) {
        return UploadAsync("sendDocument", chatId, messageThreadId, UploadFields(document.Caption, null, disableNotification), [("document", document)], cancellationToken);
    }

    public Task SendPhotoAsync(string chatId, long? messageThreadId, TelegramUpload photo, bool disableNotification, CancellationToken cancellationToken = default) {
        return UploadAsync("sendPhoto", chatId, messageThreadId, UploadFields(photo.Caption, null, disableNotification), [("photo", photo)], cancellationToken);
    }

    public Task SendMediaGroupAsync(string chatId, long? messageThreadId, IReadOnlyList<TelegramUpload> photos, bool disableNotification, CancellationToken cancellationToken = default) {
        var media = photos.Select((photo, index) => {
            var item = new Dictionary<string, string> { ["type"] = "photo", ["media"] = $"attach://photo{index}" };
            if(!string.IsNullOrWhiteSpace(photo.Caption)) {
                item["caption"] = photo.Caption;
            }

            return item;
        }).ToList();
        var fields = UploadFields(null, null, disableNotification);
        fields.Add(("media", JsonSerializer.Serialize(media)));
        return UploadAsync("sendMediaGroup", chatId, messageThreadId, fields, photos.Select((photo, index) => ($"photo{index}", photo)).ToList(), cancellationToken);
    }

    private static List<(string Key, string Value)> UploadFields(string? caption, string? replyToMessageId, bool disableNotification) {
        var fields = new List<(string Key, string Value)>();
        if(!string.IsNullOrWhiteSpace(caption)) {
            fields.Add(("caption", caption));
        }

        if(!string.IsNullOrWhiteSpace(replyToMessageId) && long.TryParse(replyToMessageId, out var replyId)) {
            fields.Add(("reply_to_message_id", replyId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if(disableNotification) {
            fields.Add(("disable_notification", "true"));
        }

        return fields;
    }

    private async Task UploadAsync(
        string method,
        string chatId,
        long? messageThreadId,
        IReadOnlyList<(string Key, string Value)> fields,
        IReadOnlyList<(string Field, TelegramUpload File)> files,
        CancellationToken cancellationToken) {
        EnsureConfigured();
        if(files.Any(f => f.File.Content.Length == 0)) {
            throw new InvalidOperationException($"Cannot send an empty file to Telegram ({method}).");
        }

        var url = $"{_options.ApiBaseUrl.TrimEnd('/')}/bot{_options.BotToken}/{method}";
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId), "chat_id");
        if(messageThreadId is { } threadId) {
            form.Add(new StringContent(threadId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "message_thread_id");
        }

        foreach(var (key, value) in fields) {
            form.Add(new StringContent(value), key);
        }

        foreach(var (field, file) in files) {
            var fileContent = new ByteArrayContent(file.Content);
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(file.MimeType) ? "application/octet-stream" : file.MimeType);
            form.Add(fileContent, field, file.FileName);
        }

        using var response = await ThrowIfRateLimitedAsync(method, await _httpClient.PostAsync(url, form, cancellationToken), cancellationToken);
        if(!response.IsSuccessStatusCode) {
            ThrowIfSendFailed(method, messageThreadId, response, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    public async Task<(byte[] Content, string? FilePath)> DownloadFileAsync(string fileId, CancellationToken cancellationToken = default) {
        using var metaResponse = await PostAsync("getFile", new { file_id = fileId }, cancellationToken);
        var metaBody = await metaResponse.Content.ReadAsStringAsync(cancellationToken);
        using var metaDocument = JsonDocument.Parse(metaBody);
        if(!metaDocument.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) {
            if(metaBody.Contains("file is too big", StringComparison.OrdinalIgnoreCase)) {
                throw new IAConector.Abstractions.Chat.ChatAttachmentTooLargeException(null, MaxDownloadBytes);
            }

            throw new InvalidOperationException($"Telegram getFile failed: {metaBody}");
        }

        var result = metaDocument.RootElement.GetProperty("result");
        if(result.TryGetProperty("file_size", out var sizeProp) && sizeProp.TryGetInt64(out var size) && size > MaxDownloadBytes) {
            throw new IAConector.Abstractions.Chat.ChatAttachmentTooLargeException(size, MaxDownloadBytes);
        }

        var filePath = result.TryGetProperty("file_path", out var pathProp)
            ? pathProp.GetString()
            : null;
        if(string.IsNullOrWhiteSpace(filePath)) {
            throw new InvalidOperationException("Telegram file_path was empty.");
        }

        var downloadUrl = $"{_options.ApiBaseUrl.TrimEnd('/')}/file/bot{_options.BotToken}/{filePath}";
        using var downloadResponse = await _httpClient.GetAsync(downloadUrl, cancellationToken);
        var bytes = await downloadResponse.Content.ReadAsByteArrayAsync(cancellationToken);
        if(!downloadResponse.IsSuccessStatusCode) {
            throw new InvalidOperationException($"Telegram file download failed ({(int)downloadResponse.StatusCode}).");
        }

        return (bytes, filePath);
    }

    public async Task<long> CreateForumTopicAsync(string chatId, string name, CancellationToken cancellationToken = default) {
        using var response = await PostAsync("createForumTopic", Payload(chatId, null, ("name", name)), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        ThrowIfTopicCallFailed("createForumTopic", response, body);

        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("result").GetProperty("message_thread_id").GetInt64();
    }

    public Task EditForumTopicAsync(string chatId, long messageThreadId, string name, CancellationToken cancellationToken = default) {
        return TopicCallAsync("editForumTopic", Payload(chatId, messageThreadId, ("name", name)), cancellationToken);
    }

    public Task CloseForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return TopicCallAsync("closeForumTopic", Payload(chatId, messageThreadId), cancellationToken);
    }

    public Task ReopenForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return TopicCallAsync("reopenForumTopic", Payload(chatId, messageThreadId), cancellationToken);
    }

    public Task DeleteForumTopicAsync(string chatId, long messageThreadId, CancellationToken cancellationToken = default) {
        return TopicCallAsync("deleteForumTopic", Payload(chatId, messageThreadId), cancellationToken);
    }

    public async Task<IReadOnlyList<(string Emoji, string CustomEmojiId)>> GetForumTopicIconStickersAsync(CancellationToken cancellationToken = default) {
        using var response = await PostAsync("getForumTopicIconStickers", new Dictionary<string, object?>(), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if(!response.IsSuccessStatusCode) {
            throw new InvalidOperationException($"Telegram getForumTopicIconStickers failed ({(int)response.StatusCode}): {body}");
        }

        using var document = JsonDocument.Parse(body);
        var icons = new List<(string Emoji, string CustomEmojiId)>();
        foreach(var sticker in document.RootElement.GetProperty("result").EnumerateArray()) {
            var emoji = sticker.TryGetProperty("emoji", out var e) ? e.GetString() : null;
            var id = sticker.TryGetProperty("custom_emoji_id", out var i) ? i.GetString() : null;
            if(!string.IsNullOrEmpty(emoji) && !string.IsNullOrEmpty(id)) {
                icons.Add((emoji, id));
            }
        }

        return icons;
    }

    public async Task<bool> EditForumTopicIconAsync(string chatId, long messageThreadId, string customEmojiId, CancellationToken cancellationToken = default) {
        await TopicCallAsync("editForumTopic", Payload(chatId, messageThreadId, ("icon_custom_emoji_id", customEmojiId)), cancellationToken);
        return true;
    }

    private async Task TopicCallAsync(string method, object payload, CancellationToken cancellationToken) {
        using var response = await PostAsync(method, payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        ThrowIfTopicCallFailed(method, response, body);
    }

    private static void ThrowIfTopicCallFailed(string method, HttpResponseMessage response, string body) {
        if(response.IsSuccessStatusCode || body.Contains("TOPIC_NOT_MODIFIED", StringComparison.OrdinalIgnoreCase)) {
            return;
        }

        if(IsTopicMissing(body)) {
            throw new IAConector.Abstractions.Chat.ChatTopicNotFoundException($"Telegram {method}: el tema ya no existe ({body}).");
        }

        throw new InvalidOperationException($"Telegram {method} failed ({(int)response.StatusCode}): {body}");
    }

    private static void ThrowIfSendFailed(string method, long? messageThreadId, HttpResponseMessage response, string body) {
        if(response.IsSuccessStatusCode) {
            return;
        }

        if(messageThreadId != null && IsTopicMissing(body)) {
            throw new IAConector.Abstractions.Chat.ChatTopicNotFoundException($"Telegram {method}: el tema {messageThreadId} ya no existe ({body}).");
        }

        throw new InvalidOperationException($"Telegram {method} failed ({(int)response.StatusCode}): {body}");
    }

    private static bool IsTopicMissing(string body) {
        return body.Contains("TOPIC_ID_INVALID", StringComparison.OrdinalIgnoreCase)
            || body.Contains("TOPIC_DELETED", StringComparison.OrdinalIgnoreCase)
            || body.Contains("thread not found", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<JsonElement> CallAsync(string method, object payload, CancellationToken cancellationToken) {
        using var response = await PostAsync(method, payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body);
        return ResultOf(method, document.RootElement, body).Clone();
    }

    private static JsonElement ResultOf(string method, JsonElement root, string body) {
        if(!root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True || !root.TryGetProperty("result", out var result)) {
            throw new InvalidOperationException($"Telegram {method} failed: {body}");
        }

        return result;
    }

    private static string? OptionalString(JsonElement element, string property) {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static bool IsTrue(JsonElement element, string property) {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
    }

    private static Dictionary<string, object?> Payload(string chatId, long? messageThreadId, params (string Key, object? Value)[] fields) {
        var payload = new Dictionary<string, object?> { ["chat_id"] = chatId };
        if(messageThreadId != null) {
            payload["message_thread_id"] = messageThreadId;
        }

        foreach(var (key, value) in fields) {
            payload[key] = value;
        }

        return payload;
    }

    private async Task<HttpResponseMessage> PostAsync(string method, object payload, CancellationToken cancellationToken) {
        EnsureConfigured();
        var url = $"{_options.ApiBaseUrl.TrimEnd('/')}/bot{_options.BotToken}/{method}";
        var json = JsonSerializer.Serialize(payload, _jsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await ThrowIfRateLimitedAsync(method, await _httpClient.PostAsync(url, content, cancellationToken), cancellationToken);
    }

    private static async Task<HttpResponseMessage> ThrowIfRateLimitedAsync(string method, HttpResponseMessage response, CancellationToken cancellationToken) {
        if(response.StatusCode != System.Net.HttpStatusCode.TooManyRequests) {
            return response;
        }

        using(response) {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new TelegramRateLimitedException(method, ReadRetryAfter(body), body);
        }
    }

    private static TimeSpan ReadRetryAfter(string body) {
        try {
            using var document = JsonDocument.Parse(body);
            if(document.RootElement.TryGetProperty("parameters", out var parameters)
                && parameters.TryGetProperty("retry_after", out var retryAfter)
                && retryAfter.TryGetInt32(out var seconds)
                && seconds > 0) {
                return TimeSpan.FromSeconds(seconds);
            }
        } catch(JsonException) {
        }

        return TimeSpan.FromSeconds(1);
    }

    private void EnsureConfigured() {
        if(string.IsNullOrWhiteSpace(_options.BotToken)) {
            throw new InvalidOperationException("Telegram:BotToken is not configured.");
        }
    }
}
