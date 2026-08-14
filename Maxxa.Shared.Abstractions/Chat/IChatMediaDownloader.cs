using Maxxa.Shared.Abstractions.Chat.Models;

namespace Maxxa.Shared.Abstractions.Chat;

public interface IChatMediaDownloader {
    ChatChannel Channel { get; }
    Task<DownloadedMedia> DownloadAsync(ChatAttachment attachment, CancellationToken cancellationToken = default);
}
