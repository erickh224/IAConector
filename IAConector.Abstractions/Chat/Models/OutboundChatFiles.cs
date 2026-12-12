namespace IAConector.Abstractions.Chat.Models;

public sealed class OutboundChatFiles {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;

    public bool Silent { get; init; }

    public IReadOnlyList<OutboundChatFile> Files { get; init; } = [];
}
