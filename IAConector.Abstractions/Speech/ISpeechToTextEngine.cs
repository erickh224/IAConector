namespace IAConector.Abstractions.Speech;

public interface ISpeechToTextEngine {

    bool IsEnabled { get; }

    Task<string?> TranscribeAsync(byte[] audioContent, string mimeType, string? fileName = null, CancellationToken cancellationToken = default);
}
