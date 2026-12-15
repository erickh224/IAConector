namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrControllerTarget(string Name, HerdrSession? Session);

public interface IHerdrControllerSessionManager {
    Task<HerdrControllerTarget?> FindForPrivateChatAsync(CancellationToken cancellationToken = default);
}
