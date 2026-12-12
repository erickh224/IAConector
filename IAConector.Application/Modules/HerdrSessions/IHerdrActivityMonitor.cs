using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrActivityMonitor {
    Task TickAsync(CancellationToken cancellationToken = default);

    Task<HerdrActivityButtonOutcome> HandleButtonAsync(string callbackData, ChatChannel channel, string fromUserId, string? conversationId = null, CancellationToken cancellationToken = default);
}
