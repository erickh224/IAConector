using IAConector.Infra.ClaudeCode.Options;
using IAConector.Abstractions.Agents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.ClaudeCode;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddClaudeCodeAgentRunner(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<ClaudeCodeOptions>(configuration.GetSection(ClaudeCodeOptions.SectionName));
        services.AddScoped<ILocalAgentRunner, ClaudeCodeAgentRunner>();
        return services;
    }
}
