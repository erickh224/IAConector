using IAConector.Application.Modules.Mcp.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Mcp;

internal class McpServerManager : IMcpServerManager {

    private const string ProtectionPurpose = "IAConector.McpServerConfig.AuthorizationToken.v1";

    private readonly IUnitOfWork _unitOfWork;
    private readonly IDataProtector _protector;
    private readonly McpOptions _options;
    private readonly ILogger<McpServerManager> _logger;

    public McpServerManager(
        IUnitOfWork unitOfWork,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<McpOptions> options,
        ILogger<McpServerManager> logger) {
        _unitOfWork = unitOfWork;
        _protector = dataProtectionProvider.CreateProtector(ProtectionPurpose);
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ClaudeMcpServer>> GetEnabledServersAsync(CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<McpServerConfig>(x => x.Enabled, limit: 0);
        var servers = await _unitOfWork.Repository<McpServerConfig>().ListAsync(spec, cancellationToken);

        return servers.Select(x => new ClaudeMcpServer {
            Name = x.Name,
            Url = x.Url,
            AuthorizationToken = Unprotect(x.ProtectedAuthorizationToken, x.Name)
        }).ToList();
    }

    public async Task<IReadOnlyList<McpServerSummary>> ListAsync(CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<McpServerConfig>(limit: 0);
        spec.AddOrderBy(x => x.Name);
        var servers = await _unitOfWork.Repository<McpServerConfig>().ListAsync(spec, cancellationToken);

        return servers.Select(x => new McpServerSummary {
            Name = x.Name,
            Url = x.Url,
            Enabled = x.Enabled,
            HasCredential = !string.IsNullOrWhiteSpace(x.ProtectedAuthorizationToken)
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
                server.ProtectedAuthorizationToken = Protect(configured.AuthorizationToken);
            }

            await _unitOfWork.Repository<McpServerConfig>().UpdateAsync(server, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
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
            _logger.LogError(ex, "No se pudo descifrar el token del MCP server '{Name}'. Se usará sin autenticación.", serverName);
            return null;
        }
    }
}
