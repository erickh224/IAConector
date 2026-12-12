namespace IAConector.Abstractions.Chat.Models;

public sealed class OutboundChatFile {
    public string FileName { get; init; } = null!;
    public byte[] Content { get; init; } = [];
    public string MimeType { get; init; } = null!;
    public OutboundChatFileKind Kind { get; init; }
    public string? Caption { get; init; }
}

public enum OutboundChatFileKind {
    Photo,
    Document
}
