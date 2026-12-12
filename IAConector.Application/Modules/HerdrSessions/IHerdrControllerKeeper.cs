namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrControllerKeeper {
    Task<TimeSpan> CheckAsync(CancellationToken cancellationToken = default);
}
