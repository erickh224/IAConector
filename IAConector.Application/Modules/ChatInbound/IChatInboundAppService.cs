using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatInbound;

public interface IChatInboundAppService {
    Task<OutboundChatMessage?> HandleInboundAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}