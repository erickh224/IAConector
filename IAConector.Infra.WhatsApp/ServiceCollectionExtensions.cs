using IAConector.Infra.WhatsApp.Options;
using IAConector.Abstractions.Chat;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.WhatsApp;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddWhatsApp(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<WhatsAppOptions>(configuration.GetSection(WhatsAppOptions.SectionName));
        services.AddSingleton<WhatsAppInboundAdapter>();
        services.AddHttpClient<WhatsAppOutboundClient>();
        services.AddHttpClient<WhatsAppMediaDownloader>();
        return services;
    }
}
