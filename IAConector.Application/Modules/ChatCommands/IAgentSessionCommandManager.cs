using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;

namespace IAConector.Application.Modules.ChatCommands;

internal interface IAgentSessionCommandManager {
    Task<ChatCommandResult> ExecuteAsync(string command, string arguments, InboundChatMessage message, SessionConversationScope? topic, CancellationToken cancellationToken = default);

    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
