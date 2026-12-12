namespace IAConector.Application.Options;

/// <summary>
/// Servidores MCP remotos a sembrar al arrancar. Mismo patrón que <c>ChatAccess:Owners</c>:
/// la fuente de verdad es la config, y se sincroniza contra la base en cada arranque.
/// </summary>
public sealed class McpOptions {
    public const string SectionName = "Mcp";

    public List<McpServerBootstrapOptions> Servers { get; set; } = [];

    /// <summary>
    /// Base pública usada para armar el redirect_uri de OAuth y los links de "/mcp connect"
    /// (ej. http://localhost:5180, con el puerto de <c>Http:Port</c>). Sin esto no se puede iniciar un flow OAuth.
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}

public sealed class McpServerBootstrapOptions {
    /// <summary>Único. Es el nombre que se usa en <c>/mcp on|off</c> y en <c>mcp_server_name</c>.</summary>
    public string Name { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    /// <summary>
    /// Token en texto plano, sólo en config (nunca por chat). Vacío en un reinicio posterior no
    /// borra el token ya guardado — evita tener que repegarlo cada vez que se toca appsettings.
    /// </summary>
    public string? AuthorizationToken { get; set; }
}
