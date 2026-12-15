using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Pairing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddTelegram(this IServiceCollection services, IConfiguration configuration) {
        services.AddOptions<TelegramOptions>().Bind(configuration.GetSection(TelegramOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<TelegramOptions>, TelegramOptionsValidator>();
        services.Configure<TelegramForumOptions>(configuration.GetSection(TelegramForumOptions.SectionName));
        services.AddHttpClient<TelegramBotApi>(client => {
            client.Timeout = TimeSpan.FromSeconds(100);
        });
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TelegramRateLimiter>();
        services.AddSingleton(sp => new TelegramUpdateOffsetStore(
            TelegramUpdateOffsetStore.ResolvePath(sp.GetRequiredService<IOptions<TelegramOptions>>().Value.UpdateOffsetPath),
            sp.GetRequiredService<TimeProvider>()));
        services.AddTransient<ITelegramBotApi>(sp => new RateLimitedTelegramBotApi(
            sp.GetRequiredService<TelegramBotApi>(),
            sp.GetRequiredService<TelegramRateLimiter>(),
            sp.GetRequiredService<IOptionsMonitor<TelegramOptions>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<RateLimitedTelegramBotApi>>()));
        services.AddSingleton<TelegramInboundAdapter>();
        services.AddSingleton<TelegramOutboundClient>();
        services.AddSingleton<TelegramMediaDownloader>();
        services.AddSingleton<TelegramTopicGateway>();
        services.AddSingleton<TelegramTypingKeeper>();
        services.AddSingleton<TelegramCommandMenuPublisher>();
        services.AddSingleton<ITelegramPairingApi, TelegramPairingApi>();
        services.AddSingleton<IChatBotProfile, TelegramBotProfile>();
        return services;
    }
}
