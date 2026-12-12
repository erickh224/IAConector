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

        // Sólo Telegram implementa el indicador de "escribiendo…" y el mensaje de progreso editable
        // por ahora; WhatsApp/Google Chat no tienen un equivalente simple. La ausencia se resuelve
        // como no-op, no como error.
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

        // Botones de aprobación: sólo Telegram por ahora. Sin esto en un canal, IApprovalGate
        // rechaza automáticamente cualquier tool en política "ask" para ese canal.
        services.AddSingleton<IEnumerable<IChatApprovalPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatButtonPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        services.AddSingleton<IEnumerable<IChatKeyboardPrompt>>(sp => [
            sp.GetRequiredService<TelegramOutboundClient>()
        ]);

        // Temas de un chat (grupo de temas por sesión de herdr): sólo Telegram en modo Forum.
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
