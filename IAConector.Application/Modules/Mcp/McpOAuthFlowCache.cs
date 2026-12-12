using IAConector.Application.Modules.Mcp.Dtos;
using Microsoft.Extensions.Caching.Memory;

namespace IAConector.Application.Modules.Mcp;

/// <summary>
/// Guarda el estado efímero de un flow OAuth (code_verifier, server, redirect_uri) entre el
/// "/mcp connect" que lo arranca y el callback que Linear pega en el navegador del usuario.
/// El flowId hace de state de OAuth: si vuelve intacto, ya sabemos qué flow es y que nadie lo
/// falsificó — no hace falta un nonce separado.
/// </summary>
public interface IMcpOAuthFlowCache {
    /// <summary>Lo que dura un flow sin usarse; mientras tanto el puerto HTTP queda abierto para su callback.</summary>
    static readonly TimeSpan FlowTtl = TimeSpan.FromMinutes(10);

    /// <summary>Con qué nombre el flow tiene abierto el puerto HTTP.</summary>
    static string HttpGateKey(string flowId) => "mcp-oauth:" + flowId;

    /// <summary>Genera un flowId nuevo — se usa como <c>state</c> de OAuth antes de armar la URL de autorización.</summary>
    string NewFlowId();

    void Store(string flowId, string serverName, string codeVerifier, string redirectUri);

    /// <summary>Un solo uso: lo devuelve y lo borra. Null si no existe o ya venció (10 min de TTL).</summary>
    PendingMcpOAuthFlow? Consume(string flowId);
}

internal class McpOAuthFlowCache : IMcpOAuthFlowCache {

    private const string KeyPrefix = "mcp-oauth-flow:";

    private readonly IMemoryCache _cache;

    public McpOAuthFlowCache(IMemoryCache cache) {
        _cache = cache;
    }

    public string NewFlowId() {
        return Guid.NewGuid().ToString("N");
    }

    public void Store(string flowId, string serverName, string codeVerifier, string redirectUri) {
        var flow = new PendingMcpOAuthFlow {
            ServerName = serverName,
            CodeVerifier = codeVerifier,
            RedirectUri = redirectUri
        };
        _cache.Set(KeyPrefix + flowId, flow, IMcpOAuthFlowCache.FlowTtl);
    }

    public PendingMcpOAuthFlow? Consume(string flowId) {
        var key = KeyPrefix + flowId;
        if(!_cache.TryGetValue(key, out PendingMcpOAuthFlow? flow)) {
            return null;
        }

        _cache.Remove(key);
        return flow;
    }
}
