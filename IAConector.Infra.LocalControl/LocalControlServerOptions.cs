using IAConector.Abstractions.LocalControl;

namespace IAConector.Infra.LocalControl;

public sealed record LocalControlServerOptions {
    public const int MaxAllowedConnections = 16;

    public int MaxConnections { get; init; } = 4;

    public int MaxRequestBytes { get; init; } = LocalControlProtocol.MaxRequestBytes;

    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromMinutes(2);
}
