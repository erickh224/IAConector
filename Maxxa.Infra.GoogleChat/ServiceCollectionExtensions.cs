using Maxxa.Infra.GoogleChat.Options;
using Maxxa.Shared.Abstractions.Chat;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.GoogleChat;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddGoogleChat(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<GoogleChatOptions>(configuration.GetSection(GoogleChatOptions.SectionName));
        services.AddSingleton<GoogleChatTokenProvider>();
        services.AddSingleton<GoogleChatInboundAdapter>();
        services.AddHttpClient<GoogleChatOutboundClient>();
        services.AddHttpClient<GoogleChatMediaDownloader>();
        return services;
    }
}
