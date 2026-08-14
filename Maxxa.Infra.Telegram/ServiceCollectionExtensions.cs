using Maxxa.Infra.Telegram.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.Telegram;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddTelegram(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<TelegramOptions>(configuration.GetSection(TelegramOptions.SectionName));
        services.AddHttpClient<TelegramBotApi>(client => {
            client.Timeout = TimeSpan.FromSeconds(100);
        });
        services.AddSingleton<TelegramInboundAdapter>();
        services.AddSingleton<TelegramOutboundClient>();
        services.AddSingleton<TelegramMediaDownloader>();
        return services;
    }
}
