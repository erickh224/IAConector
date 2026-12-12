using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.Identity;

public interface IChatAccessAppService {
    Task<ChatAccessDecision> AuthorizeAsync(InboundChatMessage message, CancellationToken cancellationToken = default);

    Task BootstrapAsync(CancellationToken cancellationToken = default);
}
