namespace IAConector.Infra.Herdr.Options;

public sealed class HerdrClientOptions {
    public const string SectionName = "Herdr";

    public string ExecutablePath { get; set; } = "herdr";

    public int TimeoutSeconds { get; set; } = 15;

    public int ListCacheMilliseconds { get; set; } = 1500;
}
