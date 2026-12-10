using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

public interface IChatInboundAdapter {
    ChatChannel Channel { get; }
    Task<InboundWebhookResult> ParseWebhookAsync(InboundWebhookRequest request, CancellationToken cancellationToken = default);
}
