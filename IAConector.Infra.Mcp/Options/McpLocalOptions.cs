namespace IAConector.Infra.Mcp.Options;

/// <summary>
/// Servers MCP locales (stdio) — corren como proceso hijo en esta máquina, a diferencia de los
/// remotos (Linear, etc.) que Anthropic resuelve del otro lado. Comparte el nodo "Mcp" de config
/// con <c>McpOptions</c> (remoto): cada uno sólo lee las propiedades que declara.
/// </summary>
public sealed class McpLocalOptions {
    public const string SectionName = "Mcp";

    public List<McpLocalServerOptions> Local { get; set; } = [];
}

public sealed class McpLocalServerOptions {
    /// <summary>Único, sin "__" — se usa para namespacing de tools (<c>mcp__&lt;name&gt;__&lt;tool&gt;</c>).</summary>
    public string Name { get; set; } = string.Empty;

    public string Command { get; set; } = string.Empty;

    public List<string> Args { get; set; } = [];

    public string? WorkingDirectory { get; set; }

    public bool Enabled { get; set; }

    /// <summary>Si true, se arranca al boot; si false, se arranca solo (lazy) en el primer uso.</summary>
    public bool AutoStart { get; set; }
}
