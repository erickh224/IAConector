using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.SessionTopics;

public sealed record ChatRecipient(ChatChannel Channel, string ConversationId);

public interface IHerdrNotificationRouter {
    bool CanNotify { get; }

    Task<IReadOnlyList<ChatRecipient>> ResolveAsync(HerdrSession session, CancellationToken cancellationToken = default);

    Task<ChatRecipient?> ReplaceMissingTopicAsync(HerdrSession session, CancellationToken cancellationToken = default);

    bool IsOwner(ChatChannel channel, string userId);

    ChatRecipient? TopicOf(SessionTopicLink link);
}
