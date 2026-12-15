namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrControllerOpening(HerdrSession? Session, string? Problem) {
    public static HerdrControllerOpening Failed(string problem) => new(null, problem);
}

public interface IHerdrControllerKeeper {
    Task<TimeSpan> CheckAsync(CancellationToken cancellationToken = default);

    Task<HerdrControllerOpening> OpenNowAsync(CancellationToken cancellationToken = default);
}
