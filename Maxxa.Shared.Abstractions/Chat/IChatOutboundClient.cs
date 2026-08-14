using Maxxa.Shared.Abstractions.Chat.Models;

namespace Maxxa.Shared.Abstractions.Chat;

public interface IChatOutboundClient {
    ChatChannel Channel { get; }
    Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default);
    Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default);
}
