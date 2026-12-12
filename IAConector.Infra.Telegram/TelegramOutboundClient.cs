using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public sealed class TelegramOutboundClient : IChatOutboundClient, IChatFileSender, IChatTypingIndicator, IChatReactions, IChatProgressReporter, IChatApprovalPrompt, IChatButtonPrompt, IChatKeyboardPrompt, IChatTextRequest {

    private const int MaxTelegramMessageLength = 4096;
    private const int FormattedChunkChars = 3800;
    private const string TypingAction = "typing";
    private const int MaxAlbumPhotos = 10;

    /// <summary>Prefijo del callback_data: <c>approval:approve:&lt;id&gt;</c> / <c>approval:reject:&lt;id&gt;</c>.</summary>
    public const string ApprovalCallbackPrefix = "approval:";

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramOptions _options;

    public TelegramOutboundClient(ITelegramBotApi botApi, IOptions<TelegramOptions> options) {
        _botApi = botApi;
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public async Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var address = ChatAddress.Parse(message.ConversationId);
        var parts = TelegramMarkdown.Split(TelegramBoxTables.ToMarkdown(message.Text, out _), FormattedChunkChars).Where(chunk => chunk.Length > 0).ToList();
        var first = Math.Clamp(message.SkipParts, 0, parts.Count);
        var replyTo = first == 0 ? message.ReplyToMessageId : null;
        IReadOnlyList<IReadOnlyList<TelegramInlineButton>> keyboard = message.Buttons.Count > 0
            ? [message.Buttons.Select(b => new TelegramInlineButton(b.Text, b.Url == null ? b.CallbackData : null, b.Url)).ToList()]
            : [];
        for(var index = first; index < parts.Count; index++) {
            var silent = message.Silent || index > 0;
            try {
                var buttons = index == parts.Count - 1 ? keyboard : [];
                await _botApi.SendFormattedTextAsync(address.ChatId, address.ThreadId, TelegramMarkdown.ToHtml(parts[index]), parts[index], replyTo, silent, buttons, cancellationToken);
            } catch(Exception ex) when(index > first && !cancellationToken.IsCancellationRequested && ex is not ChatTopicNotFoundException) {
                throw new ChatPartialDeliveryException(index, parts.Count, ex);
            }

            replyTo = null;
        }
    }

    public async Task SendTypingAsync(string conversationId, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var address = ChatAddress.Parse(conversationId);
        await _botApi.SendChatActionAsync(address.ChatId, address.ThreadId, TypingAction, cancellationToken);
    }

    public async Task<bool> ReactAsync(string conversationId, string messageId, string emoji, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || !long.TryParse(messageId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) {
            return false;
        }

        try {
            return await _botApi.SetMessageReactionAsync(ChatAddress.Parse(conversationId).ChatId, id, emoji, cancellationToken);
        } catch(Exception ex) when(ex is HttpRequestException or InvalidOperationException or TaskCanceledException && !cancellationToken.IsCancellationRequested) {
            return false;
        }
    }

    public async Task<string?> StartAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return null;
        }

        var address = ChatAddress.Parse(conversationId);
        var messageId = await _botApi.SendEditableTextAsync(address.ChatId, address.ThreadId, text, cancellationToken);
        return messageId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<string?> TryStartAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return null;
        }

        var address = ChatAddress.Parse(conversationId);
        var messageId = await _botApi.TrySendEditableTextAsync(address.ChatId, address.ThreadId, text, cancellationToken);
        return messageId?.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<bool> TryUpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || !long.TryParse(messageHandle, out var messageId)) {
            return false;
        }

        return await _botApi.TryEditMessageTextAsync(ChatAddress.Parse(conversationId).ChatId, messageId, text, cancellationToken);
    }

    public async Task UpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || !long.TryParse(messageHandle, out var messageId)) {
            return;
        }

        await _botApi.EditMessageTextAsync(ChatAddress.Parse(conversationId).ChatId, messageId, text, cancellationToken);
    }

    public async Task SendAsync(string conversationId, Guid approvalId, string toolName, string argumentsSummary, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var text = $"🔒 Pedido de aprobación\nHerramienta: {toolName}\n{argumentsSummary}\n\n¿Permitir esta ejecución?";
        var buttons = new (string Text, string CallbackData)[] {
            ("✅ Permitir", $"{ApprovalCallbackPrefix}approve:{approvalId}"),
            ("❌ Rechazar", $"{ApprovalCallbackPrefix}reject:{approvalId}")
        };

        var address = ChatAddress.Parse(conversationId);
        await _botApi.SendTextWithButtonsAsync(address.ChatId, address.ThreadId, text, buttons, cancellationToken);
    }

    public async Task SendWithButtonsAsync(string conversationId, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        // Los avisos van en texto plano; solo si traen una tabla de caja se mandan con formato, para que la tabla se lea.
        var withTables = TelegramBoxTables.ToMarkdown(text, out var hadTables);
        var safeText = withTables.Length > MaxTelegramMessageLength ? withTables[..(MaxTelegramMessageLength - 1)] + "…" : withTables;
        var address = ChatAddress.Parse(conversationId);
        var rows = buttons.Select(b => (b.Text, b.CallbackData)).ToList();
        if(hadTables) {
            await _botApi.SendFormattedTextWithButtonRowsAsync(address.ChatId, address.ThreadId, TelegramMarkdown.ToHtml(safeText), safeText, rows, cancellationToken);
        } else {
            await _botApi.SendTextWithButtonRowsAsync(address.ChatId, address.ThreadId, safeText, rows, cancellationToken);
        }
    }

    public async Task RequestTextAsync(string conversationId, string text, string placeholder, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var safeText = text.Length > MaxTelegramMessageLength ? text[..(MaxTelegramMessageLength - 1)] + "…" : text;
        var address = ChatAddress.Parse(conversationId);
        await _botApi.SendForceReplyAsync(address.ChatId, address.ThreadId, safeText, placeholder, cancellationToken);
    }

    public async Task SendKeyboardAsync(string conversationId, string text, IReadOnlyList<IReadOnlyList<ChatButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var safeText = text.Length > MaxTelegramMessageLength ? text[..(MaxTelegramMessageLength - 1)] + "…" : text;
        var address = ChatAddress.Parse(conversationId);
        var keyboard = rows.Select(r => (IReadOnlyList<TelegramInlineButton>)r.Select(b => new TelegramInlineButton(b.Text, b.Url == null ? b.CallbackData : null, b.Url)).ToList()).ToList();
        await _botApi.SendTextWithKeyboardAsync(address.ChatId, address.ThreadId, safeText, keyboard, replyToMessageId, cancellationToken);
    }

    public async Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var address = ChatAddress.Parse(document.ConversationId);
        await _botApi.SendDocumentAsync(
            address.ChatId,
            address.ThreadId,
            document.FileName,
            document.Content,
            document.Caption,
            document.ReplyToMessageId,
            document.MimeType,
            cancellationToken);
    }

    /// <summary>
    /// Las fotos van juntas en un álbum (una sola, con sendPhoto) y el resto como documento. Si Telegram no acepta una
    /// foto (tamaño o proporciones), va como documento; un tema borrado o un 429 no se reintentan de otra forma.
    /// </summary>
    public async Task SendFilesAsync(OutboundChatFiles files, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || files.Files.Count == 0) {
            return;
        }

        var address = ChatAddress.Parse(files.ConversationId);
        var photos = files.Files.Where(f => f.Kind == OutboundChatFileKind.Photo).Select(Upload).ToList();
        foreach(var album in photos.Chunk(MaxAlbumPhotos)) {
            if(album.Length > 1) {
                try {
                    await _botApi.SendMediaGroupAsync(address.ChatId, address.ThreadId, album, files.Silent, cancellationToken);
                    continue;
                } catch(InvalidOperationException ex) when(IsRejectedUpload(ex)) {
                }
            }

            foreach(var photo in album) {
                try {
                    await _botApi.SendPhotoAsync(address.ChatId, address.ThreadId, photo, files.Silent, cancellationToken);
                } catch(InvalidOperationException ex) when(IsRejectedUpload(ex)) {
                    await _botApi.SendDocumentAsync(address.ChatId, address.ThreadId, photo, files.Silent, cancellationToken);
                }
            }
        }

        foreach(var document in files.Files.Where(f => f.Kind == OutboundChatFileKind.Document)) {
            await _botApi.SendDocumentAsync(address.ChatId, address.ThreadId, Upload(document), files.Silent, cancellationToken);
        }
    }

    private static TelegramUpload Upload(OutboundChatFile file) {
        return new TelegramUpload(file.FileName, file.Content, file.MimeType, file.Caption);
    }

    private static bool IsRejectedUpload(InvalidOperationException ex) {
        return ex is not TelegramRateLimitedException;
    }
}
