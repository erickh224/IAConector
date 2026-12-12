using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Tools;

namespace IAConector.Domain.Models;

[Table("mcp_server_configs")]
public class McpServerConfig : IHasCreationTime, IHasModificationTime {
    [Key]
    public Guid Id { get; set; }

    [MaxLength(80)]
    public string Name { get; set; } = null!;

    [MaxLength(500)]
    public string Url { get; set; } = null!;

    public bool Enabled { get; set; }

    public string? ProtectedAuthorizationToken { get; set; }

    [MaxLength(20)]
    public string AuthKind { get; set; } = McpAuthKind.Static;

    public string? ProtectedRefreshToken { get; set; }

    public DateTime? AccessTokenExpiresAtUtc { get; set; }

    [MaxLength(200)]
    public string? OAuthClientId { get; set; }

    public string? ProtectedOAuthClientSecret { get; set; }

    [MaxLength(500)]
    public string? OAuthAuthorizationEndpoint { get; set; }

    [MaxLength(500)]
    public string? OAuthTokenEndpoint { get; set; }

    public bool NeedsReconnect { get; set; }

    public DateTime? AuthFailedAtUtc { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
