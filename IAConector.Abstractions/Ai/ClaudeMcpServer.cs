namespace IAConector.Abstractions.Ai;

public sealed class ClaudeMcpServer {
    public required string Name { get; init; }
    public required string Url { get; init; }

    public string? AuthorizationToken { get; init; }
}
