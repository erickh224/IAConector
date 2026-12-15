namespace IAConector.Infra.Whisper;

public sealed class VoiceNoteTooLongException : Exception {
    public VoiceNoteTooLongException(int maxSeconds)
        : base($"La nota de voz dura más de {maxSeconds} segundos.") {
        MaxSeconds = maxSeconds;
    }

    public int MaxSeconds { get; }
}
