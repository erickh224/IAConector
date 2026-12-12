namespace IAConector.Infra.EntityFramework;

public sealed class DatabaseOptions {
    public const string SectionName = "Database";

    public string Path { get; set; } = string.Empty;

    public bool EnableSensitiveDataLogging { get; set; }
}
