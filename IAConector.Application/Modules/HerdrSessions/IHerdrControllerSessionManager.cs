namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrControllerTarget(string Name, HerdrSession? Session, bool CanOpen = false);

public interface IHerdrControllerSessionManager {
    Task<HerdrControllerTarget?> FindForPrivateChatAsync(CancellationToken cancellationToken = default);

    HerdrControllerTarget? FindForTopic(string terminalId, string topicName);

    Task<HerdrControllerOpening> OpenAsync(CancellationToken cancellationToken = default);
}
