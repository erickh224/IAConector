using IAConector.Infra.GoogleChat;
using IAConector.Infra.Telegram;
using IAConector.Infra.WhatsApp;
using IAConector.Abstractions.Chat;

namespace IAConector.Worker.Services.Chat;

public static class ChatConnectorRegistration {

    public static IServiceCollection AddChatConnectors(this IServiceCollection services) {
        services.AddSingleton<IChatInboundAdapterProvider, ChatInboundAdapterProvider>();
        services.AddSingleton(new InboundMessageDeduplicator());

        services.AddSingleton<IEnumerable<IChatOutboundClient>>(sp => [
            sp.GetRequiredService<WhatsAppOutboundClient>(),
            sp.GetRequiredService<GoogleChatOutboundClient>(),
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatFileSender>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatTypingIndicator>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatTypingKeeper>>(sp => [
            sp.GetRequiredService<TelegramTypingKeeper>()
        ]);

        services.AddSingleton<IEnumerable<IChatReactions>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatProgressReporter>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatApprovalPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatButtonPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatKeyboardPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatTopicGateway>>(sp => [
            sp.GetRequiredService<TelegramTopicGateway>()
        ]);

        services.AddSingleton<IEnumerable<IChatMediaDownloader>>(sp => [
            sp.GetRequiredService<WhatsAppMediaDownloader>(),
            sp.GetRequiredService<GoogleChatMediaDownloader>(),
            sp.GetRequiredService<TelegramMediaDownloader>()
        ]);

        return services;
    }
}
