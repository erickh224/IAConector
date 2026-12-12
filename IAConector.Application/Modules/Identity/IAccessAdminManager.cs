using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;

namespace IAConector.Application.Modules.Identity;

public interface IAccessAdminManager {
    Task<ChatCommandResult> ExecuteAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default);

    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
