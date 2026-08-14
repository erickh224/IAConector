using Maxxa.Shared.Abstractions.Chat.Models;

namespace Maxxa.Shared.Abstractions.Chat;

public interface IChatInboundAdapter {
    ChatChannel Channel { get; }
    Task<InboundWebhookResult> ParseWebhookAsync(InboundWebhookRequest request, CancellationToken cancellationToken = default);
}
