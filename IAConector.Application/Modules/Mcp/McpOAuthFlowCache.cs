using IAConector.Application.Modules.Mcp.Dtos;
using Microsoft.Extensions.Caching.Memory;

namespace IAConector.Application.Modules.Mcp;

public interface IMcpOAuthFlowCache {
    static readonly TimeSpan FlowTtl = TimeSpan.FromMinutes(10);

    static string HttpGateKey(string flowId) => "mcp-oauth:" + flowId;

    string NewFlowId();

    void Store(string flowId, string serverName, string codeVerifier, string redirectUri);

    PendingMcpOAuthFlow? Consume(string flowId);
}

internal class McpOAuthFlowCache : IMcpOAuthFlowCache {

    private const string _keyPrefix = "mcp-oauth-flow:";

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
        _cache.Set(_keyPrefix + flowId, flow, IMcpOAuthFlowCache.FlowTtl);
    }

    public PendingMcpOAuthFlow? Consume(string flowId) {
        var key = _keyPrefix + flowId;
        if(!_cache.TryGetValue(key, out PendingMcpOAuthFlow? flow)) {
            return null;
        }

        _cache.Remove(key);
        return flow;
    }
}
