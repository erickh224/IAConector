namespace IAConector.Abstractions.Chat.Models;

public sealed class OutboundChatMessage {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;
    public string? ReplyToMessageId { get; init; }
    public string Text { get; init; } = null!;

    /// <summary>Sin sonido ni notificación en el teléfono. Un texto largo se parte en mensajes y solo el primero suena.</summary>
    public bool Silent { get; init; }

    /// <summary>Partes de este mismo texto que ya se entregaron en un intento anterior: el reintento manda solo las que faltan.</summary>
    public int SkipParts { get; init; }

    /// <summary>Botones de callback en una fila, bajo la última parte. Los canales sin botones los ignoran.</summary>
    public IReadOnlyList<ChatButton> Buttons { get; init; } = [];
}
