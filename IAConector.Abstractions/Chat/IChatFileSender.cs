using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

public interface IChatFileSender {
    ChatChannel Channel { get; }
    Task SendFilesAsync(OutboundChatFiles files, CancellationToken cancellationToken = default);
}
