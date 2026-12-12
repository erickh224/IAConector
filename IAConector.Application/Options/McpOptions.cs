namespace IAConector.Application.Options;

public sealed class McpOptions {
    public const string SectionName = "Mcp";

    public List<McpServerBootstrapOptions> Servers { get; set; } = [];

    public string? PublicBaseUrl { get; set; }
}

public sealed class McpServerBootstrapOptions {
    public string Name { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public string? AuthorizationToken { get; set; }
}
