using Maxxa.Infra.Anthropic.Options;
using Maxxa.Shared.Abstractions.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Maxxa.Infra.Anthropic;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddClaude(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<AnthropicOptions>(configuration.GetSection(AnthropicOptions.SectionName));
        services.AddHttpClient<IClaudeClient, ClaudeClient>((serviceProvider, client) => {
            var options = serviceProvider.GetRequiredService<IOptions<AnthropicOptions>>().Value;
            var timeout = options.TimeoutSeconds <= 0 ? 600 : options.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });
        return services;
    }
}
