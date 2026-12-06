using Maxxa.Infra.ClaudeCode.Options;
using Maxxa.Shared.Abstractions.Agents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.ClaudeCode;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddClaudeCodeAgentRunner(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<ClaudeCodeOptions>(configuration.GetSection(ClaudeCodeOptions.SectionName));
        services.AddScoped<ILocalAgentRunner, ClaudeCodeAgentRunner>();
        return services;
    }
}
