using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IAConector.Application.Modules.Mcp.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Mcp;

internal class McpServerManager : IMcpServerManager {

    private const string ProtectionPurpose = "IAConector.McpServerConfig.AuthorizationToken.v1";

    /// <summary>Margen antes del vencimiento real para disparar el refresh — evita usar un token que expira a mitad del request.</summary>
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromMinutes(2);

    private readonly IUnitOfWork _unitOfWork;
    private readonly IDataProtector _protector;
    private readonly McpOptions _options;
    private readonly HttpClient _httpClient;
    private readonly ILogger<McpServerManager> _logger;

    public McpServerManager(
        IUnitOfWork unitOfWork,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<McpOptions> options,
        HttpClient httpClient,
        ILogger<McpServerManager> logger) {
        _unitOfWork = unitOfWork;
        _protector = dataProtectionProvider.CreateProtector(ProtectionPurpose);
        _options = options.Value;
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<McpTurnServers> GetTurnServersAsync(CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<McpServerConfig>(x => x.Enabled, limit: 0);
        var servers = await _unitOfWork.Repository<McpServerConfig>().ListAsync(spec, cancellationToken);

        var ready = new List<ClaudeMcpServer>(servers.Count);
        var unavailable = new List<string>();
        foreach(var server in servers) {
            if(McpServerReadinessRules.Of(server) != McpServerReadiness.Ready) {
                unavailable.Add(server.Name);
                continue;
            }

            if(server.AuthKind == McpAuthKind.OAuth && !await EnsureFreshAccessTokenAsync(server, cancellationToken)) {
                // Refresh falló (token revocado, AS caído, etc.): no rompemos el turno completo,
                // este server simplemente no queda disponible hasta que alguien lo reconecte.
                _logger.LogWarning("MCP server '{Name}' con OAuth vencido y sin refresh válido. Se omite de este turno.", server.Name);
                unavailable.Add(server.Name);
                continue;
            }

            var token = Unprotect(server.ProtectedAuthorizationToken, server.Name);
            if(token == null) {
                unavailable.Add(server.Name);
                continue;
            }

            ready.Add(new ClaudeMcpServer { Name = server.Name, Url = server.Url, AuthorizationToken = token });
        }

        return new McpTurnServers(ready, unavailable);
    }

    public async Task MarkNeedsReconnectAsync(string name, CancellationToken cancellationToken = default) {
        var server = await FindByNameAsync(name, cancellationToken);
        if(server == null || server.NeedsReconnect) {
            return;
        }

        server.NeedsReconnect = true;
        server.AuthFailedAtUtc = DateTime.UtcNow;
        await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("MCP server '{Name}' rechazó sus credenciales: queda fuera hasta reconectarlo con /mcp connect {Name}.", name, name);
    }

    public async Task<IReadOnlyList<McpServerSummary>> ListAsync(CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<McpServerConfig>(limit: 0);
        spec.AddOrderBy(x => x.Name);
        var servers = await _unitOfWork.Repository<McpServerConfig>().ListAsync(spec, cancellationToken);

        return servers.Select(x => new McpServerSummary {
            Name = x.Name,
            Url = x.Url,
            Enabled = x.Enabled,
            HasCredential = !string.IsNullOrWhiteSpace(x.ProtectedAuthorizationToken),
            NeedsReconnect = x.NeedsReconnect
        }).ToList();
    }

    public async Task<bool> SetEnabledAsync(string name, bool enabled, CancellationToken cancellationToken = default) {
        var server = await FindByNameAsync(name, cancellationToken);
        if(server == null) {
            return false;
        }

        server.Enabled = enabled;
        await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task BootstrapAsync(CancellationToken cancellationToken = default) {
        foreach(var configured in _options.Servers) {
            if(string.IsNullOrWhiteSpace(configured.Name) || string.IsNullOrWhiteSpace(configured.Url)) {
                _logger.LogWarning("Mcp:Servers tiene una entrada incompleta (Name/Url vacíos). Se ignora.");
                continue;
            }

            var name = configured.Name.Trim();
            var server = await FindByNameAsync(name, cancellationToken);

            if(server == null) {
                server = new McpServerConfig {
                    Id = Guid.NewGuid(),
                    Name = name,
                    Url = configured.Url.Trim(),
                    Enabled = configured.Enabled,
                    AuthKind = McpAuthKind.Static,
                    ProtectedAuthorizationToken = Protect(configured.AuthorizationToken),
                    CreatedAt = DateTime.UtcNow
                };
                await _unitOfWork.Repository<McpServerConfig>().AddAsync(server, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("MCP server sembrado: {Name} ({Url}), enabled={Enabled}", name, server.Url, server.Enabled);
                continue;
            }

            server.Url = configured.Url.Trim();
            server.Enabled = configured.Enabled;
            // Un token vacío en config NO borra el que ya está guardado: si no, habría que
            // repegarlo cada vez que se toca appsettings.
            if(!string.IsNullOrWhiteSpace(configured.AuthorizationToken)) {
                var tokenChanged = !string.Equals(Unprotect(server.ProtectedAuthorizationToken, server.Name), configured.AuthorizationToken.Trim(), StringComparison.Ordinal);
                server.ProtectedAuthorizationToken = Protect(configured.AuthorizationToken);
                if(tokenChanged && server.AuthKind == McpAuthKind.Static) {
                    // Un token nuevo en config cuenta como reconectar.
                    server.NeedsReconnect = false;
                }
            }

            await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await WarnAboutUnusableServersAsync(cancellationToken);
    }

    /// <summary>Una sola vez, al arrancar: qué servers habilitados no se van a declarar a Claude y por qué.</summary>
    private async Task WarnAboutUnusableServersAsync(CancellationToken cancellationToken) {
        var spec = new GenericSpecification<McpServerConfig>(x => x.Enabled, limit: 0);
        foreach(var server in await _unitOfWork.Repository<McpServerConfig>().ListAsync(spec, cancellationToken)) {
            switch(McpServerReadinessRules.Of(server)) {
                case McpServerReadiness.MissingCredentials:
                    _logger.LogWarning("MCP server '{Name}' está habilitado pero sin credenciales: no se envía a Claude hasta conectarlo con /mcp connect {Name}.", server.Name, server.Name);
                    break;
                case McpServerReadiness.NeedsReconnect:
                    _logger.LogWarning("MCP server '{Name}' rechazó sus credenciales el {FailedAt:u}: no se envía a Claude hasta reconectarlo con /mcp connect {Name}.", server.Name, server.AuthFailedAtUtc, server.Name);
                    break;
            }
        }
    }

    public async Task<McpOAuthAuthorizationStart> PrepareOAuthAuthorizationAsync(string name, string redirectUri, string state, CancellationToken cancellationToken = default) {
        var server = await FindByNameAsync(name, cancellationToken)
            ?? throw new InvalidOperationException($"No existe un MCP server llamado '{name}'.");

        if(string.IsNullOrEmpty(server.OAuthClientId) || string.IsNullOrEmpty(server.OAuthAuthorizationEndpoint) || string.IsNullOrEmpty(server.OAuthTokenEndpoint)) {
            await RegisterOAuthClientAsync(server, redirectUri, cancellationToken);
        }

        var (verifier, challenge) = GeneratePkce();

        var query = new StringBuilder();
        AppendQuery(query, "response_type", "code");
        AppendQuery(query, "client_id", server.OAuthClientId!);
        AppendQuery(query, "redirect_uri", redirectUri);
        AppendQuery(query, "state", state);
        AppendQuery(query, "code_challenge", challenge);
        AppendQuery(query, "code_challenge_method", "S256");

        var separator = server.OAuthAuthorizationEndpoint!.Contains('?') ? '&' : '?';
        var authorizationUrl = $"{server.OAuthAuthorizationEndpoint}{separator}{query}";

        return new McpOAuthAuthorizationStart {
            AuthorizationUrl = authorizationUrl,
            CodeVerifier = verifier
        };
    }

    public async Task<bool> CompleteOAuthAuthorizationAsync(string name, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default) {
        var server = await FindByNameAsync(name, cancellationToken);
        if(server?.OAuthClientId == null || server.OAuthTokenEndpoint == null) {
            _logger.LogError("Callback OAuth para '{Name}' pero el server no tiene client_id/token_endpoint registrados.", name);
            return false;
        }

        var form = new Dictionary<string, string> {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = server.OAuthClientId,
            ["code_verifier"] = codeVerifier
        };
        var clientSecret = Unprotect(server.ProtectedOAuthClientSecret, server.Name);
        if(!string.IsNullOrEmpty(clientSecret)) {
            form["client_secret"] = clientSecret;
        }

        try {
            using var response = await _httpClient.PostAsync(server.OAuthTokenEndpoint, new FormUrlEncodedContent(form), cancellationToken);
            if(!response.IsSuccessStatusCode) {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError("Token endpoint de '{Name}' devolvió {Status}: {Body}", name, response.StatusCode, body);
                return false;
            }

            var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
            ApplyTokenResponse(server, payload);
            server.AuthKind = McpAuthKind.OAuth;
            server.NeedsReconnect = false;
            server.AuthFailedAtUtc = null;

            await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("MCP server '{Name}' conectado por OAuth.", name);
            return true;
        } catch(Exception ex) {
            _logger.LogError(ex, "Fallo intercambiando el código de autorización de '{Name}'.", name);
            return false;
        }
    }

    /// <summary>Refresca el access_token si está vencido (o por vencer). True si el server queda con un token utilizable.</summary>
    private async Task<bool> EnsureFreshAccessTokenAsync(McpServerConfig server, CancellationToken cancellationToken) {
        if(server.AccessTokenExpiresAtUtc == null || server.AccessTokenExpiresAtUtc > DateTime.UtcNow.Add(RefreshSkew)) {
            return !string.IsNullOrEmpty(server.ProtectedAuthorizationToken);
        }

        var refreshToken = Unprotect(server.ProtectedRefreshToken, server.Name);
        if(string.IsNullOrEmpty(refreshToken) || server.OAuthTokenEndpoint == null || server.OAuthClientId == null) {
            return false;
        }

        var form = new Dictionary<string, string> {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = server.OAuthClientId
        };
        var clientSecret = Unprotect(server.ProtectedOAuthClientSecret, server.Name);
        if(!string.IsNullOrEmpty(clientSecret)) {
            form["client_secret"] = clientSecret;
        }

        try {
            using var response = await _httpClient.PostAsync(server.OAuthTokenEndpoint, new FormUrlEncodedContent(form), cancellationToken);
            if(!response.IsSuccessStatusCode) {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError("Refresh de token de '{Name}' devolvió {Status}: {Body}", server.Name, response.StatusCode, body);
                return false;
            }

            var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
            ApplyTokenResponse(server, payload, keepRefreshTokenIfMissing: true, existingProtectedRefreshToken: server.ProtectedRefreshToken);

            await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        } catch(Exception ex) {
            _logger.LogError(ex, "Fallo refrescando el token OAuth de '{Name}'.", server.Name);
            return false;
        }
    }

    /// <summary>Discovery (RFC 9728 + RFC 8414) y registro dinámico de cliente (RFC 7591) contra el authorization server del MCP.</summary>
    private async Task RegisterOAuthClientAsync(McpServerConfig server, string redirectUri, CancellationToken cancellationToken) {
        var resourceUri = new Uri(server.Url);
        var origin = $"{resourceUri.Scheme}://{resourceUri.Authority}";

        var protectedResourceMetadata =
            await TryGetJsonAsync($"{origin}/.well-known/oauth-protected-resource{resourceUri.AbsolutePath}", cancellationToken)
            ?? await TryGetJsonAsync($"{origin}/.well-known/oauth-protected-resource", cancellationToken)
            ?? throw new InvalidOperationException($"El server '{server.Name}' no publica metadata de recurso protegido (RFC 9728) en {origin}. No se puede automatizar el registro OAuth.");

        var authorizationServerUrl = protectedResourceMetadata.TryGetProperty("authorization_servers", out var servers) && servers.GetArrayLength() > 0
            ? servers[0].GetString()
            : origin;

        var authServerMetadata =
            await TryGetJsonAsync($"{authorizationServerUrl!.TrimEnd('/')}/.well-known/oauth-authorization-server", cancellationToken)
            ?? throw new InvalidOperationException($"El authorization server '{authorizationServerUrl}' de '{server.Name}' no publica metadata RFC 8414.");

        var metadata = authServerMetadata;
        var authorizationEndpoint = metadata.GetProperty("authorization_endpoint").GetString()!;
        var tokenEndpoint = metadata.GetProperty("token_endpoint").GetString()!;

        if(!metadata.TryGetProperty("registration_endpoint", out var registrationEndpointProp)) {
            throw new InvalidOperationException($"'{authorizationServerUrl}' no soporta registro dinámico de cliente (RFC 7591). Hace falta un client_id manual para '{server.Name}'.");
        }
        var registrationEndpoint = registrationEndpointProp.GetString()!;

        var registrationRequest = new {
            client_name = "IAConector",
            redirect_uris = new[] { redirectUri },
            grant_types = new[] { "authorization_code", "refresh_token" },
            response_types = new[] { "code" },
            token_endpoint_auth_method = "none"
        };

        using var registrationResponse = await _httpClient.PostAsJsonAsync(registrationEndpoint, registrationRequest, cancellationToken);
        if(!registrationResponse.IsSuccessStatusCode) {
            var body = await registrationResponse.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"El registro dinámico de cliente para '{server.Name}' devolvió {registrationResponse.StatusCode}: {body}");
        }

        var registrationPayload = await registrationResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        var clientId = registrationPayload.GetProperty("client_id").GetString()!;
        var clientSecret = registrationPayload.TryGetProperty("client_secret", out var secretProp) ? secretProp.GetString() : null;

        server.OAuthClientId = clientId;
        server.ProtectedOAuthClientSecret = Protect(clientSecret);
        server.OAuthAuthorizationEndpoint = authorizationEndpoint;
        server.OAuthTokenEndpoint = tokenEndpoint;

        await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Cliente OAuth registrado dinámicamente para '{Name}' contra {AuthServer}.", server.Name, authorizationServerUrl);
    }

    private async Task<JsonElement?> TryGetJsonAsync(string url, CancellationToken cancellationToken) {
        try {
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if(!response.IsSuccessStatusCode) {
                return null;
            }
            return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        } catch(Exception ex) {
            _logger.LogWarning(ex, "No se pudo leer discovery metadata de {Url}.", url);
            return null;
        }
    }

    private void ApplyTokenResponse(McpServerConfig server, JsonElement payload, bool keepRefreshTokenIfMissing = false, string? existingProtectedRefreshToken = null) {
        var accessToken = payload.GetProperty("access_token").GetString()!;
        server.ProtectedAuthorizationToken = Protect(accessToken);

        if(payload.TryGetProperty("refresh_token", out var refreshProp)) {
            server.ProtectedRefreshToken = Protect(refreshProp.GetString());
        } else if(keepRefreshTokenIfMissing) {
            // Algunos authorization servers no rotan el refresh_token en cada renovación: si no vino uno nuevo, se conserva el actual.
            server.ProtectedRefreshToken = existingProtectedRefreshToken;
        }

        server.AccessTokenExpiresAtUtc = payload.TryGetProperty("expires_in", out var expiresProp) && expiresProp.TryGetInt32(out var expiresIn)
            ? DateTime.UtcNow.AddSeconds(expiresIn)
            : null;
    }

    private static (string Verifier, string Challenge) GeneratePkce() {
        var verifierBytes = RandomNumberGenerator.GetBytes(64);
        var verifier = Base64UrlEncode(verifierBytes);
        var challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var challenge = Base64UrlEncode(challengeBytes);
        return (verifier, challenge);
    }

    private static string Base64UrlEncode(byte[] bytes) {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static void AppendQuery(StringBuilder builder, string key, string value) {
        if(builder.Length > 0) {
            builder.Append('&');
        }
        builder.Append(key).Append('=').Append(Uri.EscapeDataString(value));
    }

    private Task<McpServerConfig?> FindByNameAsync(string name, CancellationToken cancellationToken) {
        var spec = new GenericSpecification<McpServerConfig>(x => x.Name == name, limit: 1);
        return _unitOfWork.Repository<McpServerConfig>().FirstOrDefaultAsync(spec, cancellationToken);
    }

    private string? Protect(string? plainText) {
        return string.IsNullOrWhiteSpace(plainText) ? null : _protector.Protect(plainText);
    }

    private string? Unprotect(string? protectedText, string serverName) {
        if(string.IsNullOrWhiteSpace(protectedText)) {
            return null;
        }

        try {
            return _protector.Unprotect(protectedText);
        } catch(Exception ex) {
            // Si cambió la clave de DataProtection (otra máquina, keys no persistidas) el token
            // guardado queda ilegible: mejor tratarlo como "sin credencial" que tumbar el turno.
            _logger.LogError(ex, "No se pudo descifrar un secreto del MCP server '{Name}'. Se usará sin autenticación.", serverName);
            return null;
        }
    }
}
