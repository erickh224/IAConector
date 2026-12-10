using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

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
    /// Token cifrado con <c>IDataProtector</c> (nunca en texto plano en la base). Es el valor que
    /// viaja como bearer en cada request — para <see cref="McpAuthKind.OAuth"/> es el access_token
    /// vigente, refrescado automáticamente antes de expirar. Null = server sin autenticación.
    /// </summary>
    public string? ProtectedAuthorizationToken { get; set; }

    /// <summary><see cref="McpAuthKind"/>. Determina cómo se resuelve/renueva el token de arriba.</summary>
    [MaxLength(20)]
    public string AuthKind { get; set; } = McpAuthKind.Static;

    /// <summary>Refresh token cifrado (sólo <see cref="McpAuthKind.OAuth"/>).</summary>
    public string? ProtectedRefreshToken { get; set; }

    /// <summary>Vencimiento del access_token actual. Null si no aplica (auth estática o sin auth).</summary>
    public DateTime? AccessTokenExpiresAtUtc { get; set; }

    /// <summary>client_id obtenido por registro dinámico (RFC 7591) contra el authorization server.</summary>
    [MaxLength(200)]
    public string? OAuthClientId { get; set; }

    /// <summary>client_secret cifrado, si el authorization server lo emitió (cliente confidencial).</summary>
    public string? ProtectedOAuthClientSecret { get; set; }

    [MaxLength(500)]
    public string? OAuthAuthorizationEndpoint { get; set; }

    [MaxLength(500)]
    public string? OAuthTokenEndpoint { get; set; }

    /// <summary>
    /// El server rechazó las credenciales en un turno: no se vuelve a declarar hasta que se reconecte
    /// (OAuth completo con /mcp connect o un token nuevo en config).
    /// </summary>
    public bool NeedsReconnect { get; set; }

    public DateTime? AuthFailedAtUtc { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
