namespace IAConector.Application.Options;

public sealed class LocalControlOptions {
    public const string SectionName = "LocalControl";

    public const int DefaultSessionIdleMinutes = 15;

    public const int DefaultMaxConnections = 4;

    public bool Enabled { get; set; } = true;

    public string? Endpoint { get; set; }

    public int SessionIdleMinutes { get; set; } = DefaultSessionIdleMinutes;

    public int MaxConnections { get; set; } = DefaultMaxConnections;
}
