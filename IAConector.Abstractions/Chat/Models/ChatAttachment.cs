namespace IAConector.Abstractions.Chat.Models;

public sealed class ChatAttachment {
    public string ExternalMediaId { get; init; } = null!;
    public string MimeType { get; init; } = null!;
    public string? FileName { get; init; }
    public long? SizeBytes { get; init; }
    public string? DownloadUrl { get; init; }
    public bool IsVoiceNote { get; init; }
}
