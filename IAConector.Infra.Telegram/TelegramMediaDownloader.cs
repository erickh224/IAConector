using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public sealed class TelegramMediaDownloader : IChatMediaDownloader {

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramOptions _options;

    public TelegramMediaDownloader(ITelegramBotApi botApi, IOptions<TelegramOptions> options) {
        _botApi = botApi;
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public async Task<DownloadedMedia> DownloadAsync(ChatAttachment attachment, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            throw new InvalidOperationException("Telegram connector is disabled.");
        }

        if(string.IsNullOrWhiteSpace(attachment.ExternalMediaId)) {
            throw new InvalidOperationException("Telegram attachment file_id is empty.");
        }

        if(attachment.SizeBytes > TelegramBotApi.MaxDownloadBytes) {
            throw new ChatAttachmentTooLargeException(attachment.SizeBytes, TelegramBotApi.MaxDownloadBytes);
        }

        var (content, filePath) = await _botApi.DownloadFileAsync(attachment.ExternalMediaId, cancellationToken);
        if(content.LongLength > TelegramBotApi.MaxDownloadBytes) {
            throw new ChatAttachmentTooLargeException(content.LongLength, TelegramBotApi.MaxDownloadBytes);
        }

        var fileName = attachment.FileName;
        if(string.IsNullOrWhiteSpace(fileName) && !string.IsNullOrWhiteSpace(filePath)) {
            fileName = Path.GetFileName(filePath);
        }

        return new DownloadedMedia {
            Content = content,
            MimeType = attachment.MimeType,
            FileName = fileName,
            SizeBytes = content.LongLength
        };
    }
}
