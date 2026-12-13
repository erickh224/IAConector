using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.SessionTopics;

internal interface IConversationScopeResolver {
    Task<SessionConversationScope?> ResolveAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}