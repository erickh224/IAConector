using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrActivityMonitor {
    Task TickAsync(CancellationToken cancellationToken = default);

    Task<HerdrActivityButtonOutcome> HandleButtonAsync(string callbackData, ChatChannel channel, string fromUserId, CancellationToken cancellationToken = default);
}
