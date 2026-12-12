namespace IAConector.Infra.Mcp.Options;

public sealed class McpLocalOptions {
    public const string SectionName = "Mcp";

    public List<McpLocalServerOptions> Local { get; set; } = [];
}

public sealed class McpLocalServerOptions {
    public string Name { get; set; } = string.Empty;

    public string Command { get; set; } = string.Empty;

    public List<string> Args { get; set; } = [];

    public string? WorkingDirectory { get; set; }

    public bool Enabled { get; set; }

    public bool AutoStart { get; set; }
}
