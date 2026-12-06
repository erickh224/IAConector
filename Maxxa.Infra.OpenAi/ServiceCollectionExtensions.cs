using Maxxa.Infra.OpenAi.Options;
using Maxxa.Shared.Abstractions.Speech;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Maxxa.Infra.OpenAi;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddOpenAiSpeechToText(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<OpenAiSpeechOptions>(configuration.GetSection(OpenAiSpeechOptions.SectionName));
        services.AddHttpClient<ISpeechToTextEngine, OpenAiSpeechToTextEngine>((serviceProvider, client) => {
            var options = serviceProvider.GetRequiredService<IOptions<OpenAiSpeechOptions>>().Value;
            var timeout = options.TimeoutSeconds <= 0 ? 120 : options.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });
        return services;
    }
}
