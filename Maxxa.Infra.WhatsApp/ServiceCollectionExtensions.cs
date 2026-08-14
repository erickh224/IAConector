using Maxxa.Infra.WhatsApp.Options;
using Maxxa.Shared.Abstractions.Chat;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.WhatsApp;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddWhatsApp(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<WhatsAppOptions>(configuration.GetSection(WhatsAppOptions.SectionName));
        services.AddSingleton<WhatsAppInboundAdapter>();
        services.AddHttpClient<WhatsAppOutboundClient>();
        services.AddHttpClient<WhatsAppMediaDownloader>();
        return services;
    }
}
