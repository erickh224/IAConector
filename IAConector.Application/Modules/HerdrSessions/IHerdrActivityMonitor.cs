namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrActivityMonitor {
    Task TickAsync(CancellationToken cancellationToken = default);

    Task<HerdrActivityButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, CancellationToken cancellationToken = default);
}
