namespace Maxxa.Shared.Abstractions.Mcp;

/// <summary>Una tool descubierta en un server MCP local, ya con el nombre calificado listo para exponer a Claude.</summary>
public sealed class McpToolDescriptor {
    public required string ServerName { get; init; }
    public required string ToolName { get; init; }

    /// <summary>Formato <c>mcp__&lt;server&gt;__&lt;tool&gt;</c> — evita colisiones entre servers distintos.</summary>
    public required string QualifiedName { get; init; }

    public string? Description { get; init; }
    public object InputSchema { get; init; } = new Dictionary<string, object> { ["type"] = "object" };
}
