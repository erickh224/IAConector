namespace IAConector.Abstractions.Chat.Models;

public sealed class OutboundChatFiles {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;

    /// <summary>Sin sonido ni notificación: acompañan a un mensaje que ya avisó.</summary>
    public bool Silent { get; init; }

    public IReadOnlyList<OutboundChatFile> Files { get; init; } = [];
}
