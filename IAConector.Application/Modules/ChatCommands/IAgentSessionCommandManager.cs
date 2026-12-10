using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;

namespace IAConector.Application.Modules.ChatCommands;

/// <summary>Los comandos que actúan sobre la sesión de un agente: la del tema o, en General, la del número que se indique.</summary>
internal interface IAgentSessionCommandManager {
    Task<ChatCommandResult> ExecuteAsync(string command, string arguments, InboundChatMessage message, SessionConversationScope? topic, CancellationToken cancellationToken = default);

    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
