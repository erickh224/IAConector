using IAConector.Abstractions.Speech;
using IAConector.Infra.Whisper.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IAConector.Infra.Whisper;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddWhisperTranscription(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<VoiceOptions>(configuration.GetSection(VoiceOptions.SectionName));
        services.AddHttpClient(WhisperModelStore.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<WhisperModelStore>();
        services.AddSingleton<IVoiceTranscriber, WhisperVoiceTranscriber>();
        return services;
    }
}
