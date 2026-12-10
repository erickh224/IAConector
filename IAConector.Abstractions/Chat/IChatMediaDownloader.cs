using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

public interface IChatMediaDownloader {
    ChatChannel Channel { get; }
    Task<DownloadedMedia> DownloadAsync(ChatAttachment attachment, CancellationToken cancellationToken = default);
}
