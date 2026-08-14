using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;

namespace IAConector.Domain.Models;

/// <summary>
/// Un servidor MCP remoto habilitado para el bot (Linear, Google, etc.). Anthropic se conecta
/// a él directamente — nuestro código nunca lo toca, sólo lo declara en cada request.
/// </summary>
[Table("mcp_server_configs", Schema = "api")]
public class McpServerConfig : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    /// <summary>Único. Es el <c>mcp_server_name</c> que referencia el <c>mcp_toolset</c>.</summary>
    [MaxLength(80)]
    public string Name { get; set; } = null!;

    [MaxLength(500)]
    public string Url { get; set; } = null!;

    public bool Enabled { get; set; }

    /// <summary>
    /// Token cifrado con <c>IDataProtector</c> (nunca en texto plano en la base). Null = server
    /// sin autenticación.
    /// </summary>
    public string? ProtectedAuthorizationToken { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
