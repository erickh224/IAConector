namespace IAConector.Application.Modules.Mcp.Dtos;

/// <summary>Para listar servers por chat — nunca incluye el token.</summary>
public sealed class McpServerSummary {
    public required string Name { get; init; }
    public required string Url { get; init; }
    public required bool Enabled { get; init; }
    public required bool HasCredential { get; init; }
    public bool NeedsReconnect { get; init; }
}
