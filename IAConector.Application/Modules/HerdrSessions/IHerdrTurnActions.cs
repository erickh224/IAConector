using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrTurnPress(string CallbackData, ChatChannel Channel, string FromUserId, string ConversationId, string? MessageId);

public interface IHerdrTurnActions {
    Task<string> HandleButtonAsync(HerdrTurnPress press, CancellationToken cancellationToken = default);
}
