namespace IAConector.Abstractions.Chat;

/// <summary>El canal no deja bajar el adjunto por su tamaño (en Telegram, más de 20 MB para un bot).</summary>
public sealed class ChatAttachmentTooLargeException : Exception {
    public ChatAttachmentTooLargeException(long? sizeBytes, long maxBytes)
        : base($"El adjunto pesa más de lo que el canal deja bajar ({maxBytes / (1024 * 1024)} MB).") {
        SizeBytes = sizeBytes;
        MaxBytes = maxBytes;
    }

    /// <summary>Lo que pesa, si el canal lo informó.</summary>
    public long? SizeBytes { get; }

    public long MaxBytes { get; }
}
