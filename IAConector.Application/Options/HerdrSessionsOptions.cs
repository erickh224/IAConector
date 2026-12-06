namespace IAConector.Application.Options;

public sealed class HerdrSessionsOptions {
    public const string SectionName = "Herdr";

    public bool Enabled { get; set; }

    /// <summary>Solo se ven las sesiones cuyo cwd cuelga de esta carpeta. Vacío = ninguna.</summary>
    public string AllowedRootPath { get; set; } = string.Empty;

    public int DefaultReadLines { get; set; } = 40;

    public int MaxReadLines { get; set; } = 200;

    public int MaxReadChars { get; set; } = 3500;
}
