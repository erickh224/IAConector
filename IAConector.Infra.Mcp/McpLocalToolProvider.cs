using System.Collections.Concurrent;
using System.Text.Json;
using IAConector.Infra.Mcp.Options;
using IAConector.Infra.Mcp.Transport;
using IAConector.Abstractions.Mcp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Mcp;

internal sealed class McpLocalToolProvider : IMcpLocalToolProvider, IAsyncDisposable {

    private const string _qualifiedPrefix = "mcp__";

    private readonly IOptionsMonitor<McpLocalOptions> _options;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<McpLocalToolProvider> _logger;
    private readonly ConcurrentDictionary<string, McpStdioServerProcess> _servers = new(StringComparer.OrdinalIgnoreCase);

    public McpLocalToolProvider(IOptionsMonitor<McpLocalOptions> options, ILoggerFactory loggerFactory, ILogger<McpLocalToolProvider> logger) {
        _options = options;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default) {
        var configured = _options.CurrentValue.Local.Where(s => s.Enabled).ToList();
        var descriptors = new List<McpToolDescriptor>();

        foreach(var config in configured) {
            IReadOnlyList<JsonElement> tools;
            try {
                var process = GetOrCreateServer(config);
                var result = await process.ListToolsAsync(cancellationToken);
                tools = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("tools", out var toolsProp) && toolsProp.ValueKind == JsonValueKind.Array
                    ? toolsProp.EnumerateArray().ToList()
                    : [];
            } catch(Exception ex) {
                _logger.LogWarning(ex, "No se pudo listar tools del MCP local '{Server}'.", config.Name);
                continue;
            }

            foreach(var tool in tools) {
                var toolName = tool.GetProperty("name").GetString();
                if(string.IsNullOrWhiteSpace(toolName)) {
                    continue;
                }

                var description = tool.TryGetProperty("description", out var descriptionProp) ? descriptionProp.GetString() : null;
                var inputSchema = tool.TryGetProperty("inputSchema", out var schemaProp)
                    ? JsonSerializer.Deserialize<object>(schemaProp.GetRawText())!
                    : new Dictionary<string, object> { ["type"] = "object" };

                descriptors.Add(new McpToolDescriptor {
                    ServerName = config.Name,
                    ToolName = toolName,
                    QualifiedName = BuildQualifiedName(config.Name, toolName),
                    Description = description,
                    InputSchema = inputSchema
                });
            }
        }

        return descriptors;
    }

    public async Task<McpToolCallResult> CallToolAsync(string qualifiedName, string argumentsJson, CancellationToken cancellationToken = default) {
        var (serverName, toolName) = ParseQualifiedName(qualifiedName);
        var config = _options.CurrentValue.Local.FirstOrDefault(s => s.Enabled && s.Name.Equals(serverName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No hay un MCP local habilitado llamado '{serverName}'.");

        var process = GetOrCreateServer(config);
        using var argumentsDocument = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
        var result = await process.CallToolAsync(toolName, argumentsDocument.RootElement, cancellationToken);

        var isError = result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty("isError", out var errorProp)
            && errorProp.ValueKind == JsonValueKind.True;

        var text = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("content", out var contentProp) && contentProp.ValueKind == JsonValueKind.Array
            ? string.Join("\n", contentProp.EnumerateArray()
                .Where(block => block.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "text")
                .Select(block => block.TryGetProperty("text", out var textProp) ? textProp.GetString() : null)
                .Where(text => !string.IsNullOrEmpty(text)))
            : result.GetRawText();

        return new McpToolCallResult { Text = text, IsError = isError };
    }

    public async Task WarmUpAsync(CancellationToken cancellationToken = default) {
        var autoStart = _options.CurrentValue.Local.Where(s => s.Enabled && s.AutoStart).ToList();
        foreach(var config in autoStart) {
            try {
                await GetOrCreateServer(config).EnsureStartedAsync(cancellationToken);
            } catch(Exception ex) {
                _logger.LogWarning(ex, "No se pudo pre-arrancar el MCP local '{Server}' (AutoStart). Quedará en lazy start.", config.Name);
            }
        }
    }

    private McpStdioServerProcess GetOrCreateServer(McpLocalServerOptions config) {
        return _servers.GetOrAdd(config.Name, _ => new McpStdioServerProcess(
            config.Name, config.Command, config.Args, config.WorkingDirectory,
            _loggerFactory.CreateLogger($"IAConector.Infra.Mcp.{config.Name}")));
    }

    private static string BuildQualifiedName(string serverName, string toolName) {
        return $"{_qualifiedPrefix}{serverName}__{toolName}";
    }

    private static (string ServerName, string ToolName) ParseQualifiedName(string qualifiedName) {
        if(!qualifiedName.StartsWith(_qualifiedPrefix, StringComparison.Ordinal)) {
            throw new InvalidOperationException($"'{qualifiedName}' no es una tool de MCP local.");
        }

        var rest = qualifiedName[_qualifiedPrefix.Length..];
        var separatorIndex = rest.IndexOf("__", StringComparison.Ordinal);
        if(separatorIndex < 0) {
            throw new InvalidOperationException($"Nombre de tool MCP local mal formado: '{qualifiedName}'.");
        }

        return (rest[..separatorIndex], rest[(separatorIndex + 2)..]);
    }

    public async ValueTask DisposeAsync() {
        foreach(var server in _servers.Values) {
            await server.DisposeAsync();
        }
    }
}
