using IAConector.Infra.GoogleChat;
using IAConector.Infra.Telegram;
using IAConector.Infra.WhatsApp;
using IAConector.Abstractions.Chat;

namespace IAConector.Worker.Services.Chat;

public sealed class ChatInboundAdapterProvider : IChatInboundAdapterProvider {

    private readonly IReadOnlyDictionary<ChatChannel, IChatInboundAdapter> _adapters;

    public ChatInboundAdapterProvider(
        WhatsAppInboundAdapter whatsAppInboundAdapter,
        GoogleChatInboundAdapter googleChatInboundAdapter,
        TelegramInboundAdapter telegramInboundAdapter) {
        _adapters = new Dictionary<ChatChannel, IChatInboundAdapter> {
            [ChatChannel.WhatsApp] = whatsAppInboundAdapter,
            [ChatChannel.GoogleChat] = googleChatInboundAdapter,
            [ChatChannel.Telegram] = telegramInboundAdapter
        };
    }

    public IChatInboundAdapter GetAdapter(ChatChannel channel) {
        if(_adapters.TryGetValue(channel, out var adapter)) {
            return adapter;
        }

        throw new InvalidOperationException($"No inbound adapter registered for channel {channel}.");
    }
}
