using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.SessionMedia;

public interface ISessionAttachmentInbox {

    Task<string?> AcceptAsync(InboundChatMessage message, string sessionSelector, CancellationToken cancellationToken = default);

    Task FlushPendingAsync(ChatChannel channel, string conversationId, CancellationToken cancellationToken = default);
}
