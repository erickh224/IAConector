namespace IAConector.Abstractions.Speech;

public interface IVoiceTranscriber {
    Task<VoiceTranscription> TranscribeAsync(string audioPath, CancellationToken cancellationToken = default);
}
