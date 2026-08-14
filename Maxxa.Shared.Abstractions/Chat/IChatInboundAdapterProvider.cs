namespace Maxxa.Shared.Abstractions.Chat;

public interface IChatInboundAdapterProvider {
    IChatInboundAdapter GetAdapter(ChatChannel channel);
}
