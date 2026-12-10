using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant.Scopes;

internal interface IConversationScopeResolver {
    Task<IConversationScope> ResolveAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}
