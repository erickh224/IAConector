namespace IAConector.Abstractions.Chat;

public interface IChatInboundAdapterProvider {
    IChatInboundAdapter GetAdapter(ChatChannel channel);
}
