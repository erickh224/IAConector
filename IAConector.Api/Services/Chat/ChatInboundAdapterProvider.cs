using Maxxa.Infra.GoogleChat;
using Maxxa.Infra.Telegram;
using Maxxa.Infra.WhatsApp;
using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Api.Services.Chat;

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
