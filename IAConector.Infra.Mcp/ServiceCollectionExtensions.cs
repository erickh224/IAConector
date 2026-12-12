using IAConector.Infra.Mcp.Options;
using IAConector.Abstractions.Mcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.Mcp;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddMcpLocal(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<McpLocalOptions>(configuration.GetSection(McpLocalOptions.SectionName));
        services.AddSingleton<IMcpLocalToolProvider, McpLocalToolProvider>();
        return services;
    }
}
