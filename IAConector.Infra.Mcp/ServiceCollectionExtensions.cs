using IAConector.Infra.Mcp.Options;
using IAConector.Abstractions.Mcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.Mcp;

public static class ServiceCollectionExtensions {

    /// <summary>
    /// Servers MCP locales (stdio). Singleton a propósito: un proceso hijo por server, con su propio
    /// ciclo de vida — nada que ver con el scope por request/job del resto de la app.
    /// </summary>
    public static IServiceCollection AddMcpLocal(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<McpLocalOptions>(configuration.GetSection(McpLocalOptions.SectionName));
        services.AddSingleton<IMcpLocalToolProvider, McpLocalToolProvider>();
        return services;
    }
}
