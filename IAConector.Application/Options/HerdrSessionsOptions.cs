namespace IAConector.Application.Options;

public sealed class HerdrSessionsOptions {
    public const string SectionName = "Herdr";

    public bool Enabled { get; set; }

    public string AllowedRootPath { get; set; } = string.Empty;

    public int DefaultReadLines { get; set; } = 40;

    public int MaxReadLines { get; set; } = 200;

    public int MaxReadChars { get; set; } = 3500;

    public int RadarReadLines { get; set; } = 60;

    public int RadarTailLines { get; set; } = 6;

    public int RadarTailChars { get; set; } = 500;
}
