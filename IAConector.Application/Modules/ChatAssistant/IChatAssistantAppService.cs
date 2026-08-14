using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

public interface IChatAssistantAppService {
    Task<OutboundChatMessage?> HandleInboundAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}
