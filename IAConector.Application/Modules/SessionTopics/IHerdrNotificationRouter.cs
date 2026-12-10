using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Application.Modules.SessionTopics;

public sealed record ChatRecipient(ChatChannel Channel, string ConversationId);

/// <summary>A quién avisar de lo que pasa en una sesión: a su tema en modo Forum, y si no tiene, a los owners por privado.</summary>
public interface IHerdrNotificationRouter {
    bool CanNotify { get; }

    Task<IReadOnlyList<ChatRecipient>> ResolveAsync(HerdrSession session, CancellationToken cancellationToken = default);

    bool IsOwner(ChatChannel channel, string userId);
}
