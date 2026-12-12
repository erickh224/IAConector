namespace IAConector.Abstractions.Chat;

public sealed class ChatAttachmentTooLargeException : Exception {
    public ChatAttachmentTooLargeException(long? sizeBytes, long maxBytes)
        : base($"El adjunto pesa más de lo que el canal deja bajar ({maxBytes / (1024 * 1024)} MB).") {
        SizeBytes = sizeBytes;
        MaxBytes = maxBytes;
    }

    public long? SizeBytes { get; }

    public long MaxBytes { get; }
}
