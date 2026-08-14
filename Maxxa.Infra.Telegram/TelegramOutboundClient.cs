using Maxxa.Infra.Telegram.Options;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace Maxxa.Infra.Telegram;

public sealed class TelegramOutboundClient : IChatOutboundClient, IChatTypingIndicator, IChatProgressReporter {

    private const int MaxTelegramMessageLength = 4096;
    private const string TypingAction = "typing";

    private readonly TelegramBotApi _botApi;
    private readonly TelegramOptions _options;

    public TelegramOutboundClient(TelegramBotApi botApi, IOptions<TelegramOptions> options) {
        _botApi = botApi;
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public async Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        var chunks = SplitMessage(message.Text, MaxTelegramMessageLength);
        var replyTo = message.ReplyToMessageId;
        foreach(var chunk in chunks) {
            await _botApi.SendTextAsync(message.ConversationId, chunk, replyTo, cancellationToken);
            replyTo = null;
        }
    }

    public async Task SendTypingAsync(string conversationId, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        await _botApi.SendChatActionAsync(conversationId, TypingAction, cancellationToken);
    }

    public async Task<string?> StartAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return null;
        }

        var messageId = await _botApi.SendEditableTextAsync(conversationId, text, cancellationToken);
        return messageId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task UpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || !long.TryParse(messageHandle, out var messageId)) {
            return;
        }

        await _botApi.EditMessageTextAsync(conversationId, messageId, text, cancellationToken);
    }

    public async Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        await _botApi.SendDocumentAsync(
            document.ConversationId,
            document.FileName,
            document.Content,
            document.Caption,
            document.ReplyToMessageId,
            document.MimeType,
            cancellationToken);
    }

    private static IEnumerable<string> SplitMessage(string text, int maxLength) {
        if(string.IsNullOrEmpty(text)) {
            yield return string.Empty;
            yield break;
        }

        for(var i = 0; i < text.Length; i += maxLength) {
            var length = Math.Min(maxLength, text.Length - i);
            yield return text.Substring(i, length);
        }
    }
}
