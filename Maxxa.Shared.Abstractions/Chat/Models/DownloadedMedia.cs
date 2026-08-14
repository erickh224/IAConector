namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class DownloadedMedia {
    public byte[] Content { get; init; } = [];
    public string MimeType { get; init; } = null!;
    public string? FileName { get; init; }
    public long SizeBytes { get; init; }
}
