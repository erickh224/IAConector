namespace IAConector.Abstractions.Speech;

public enum VoiceTranscriptionOutcome {
    Transcribed,
    Disabled,
    ModelDownloading,
    ModelUnavailable,
    TooLong,
    Failed
}

public sealed record VoiceTranscription(VoiceTranscriptionOutcome Outcome, string Text = "") {

    public bool HasText => Outcome == VoiceTranscriptionOutcome.Transcribed && !string.IsNullOrWhiteSpace(Text);

    public static VoiceTranscription Transcribed(string text) {
        return new VoiceTranscription(VoiceTranscriptionOutcome.Transcribed, text.Trim());
    }

    public static VoiceTranscription Unavailable(VoiceTranscriptionOutcome outcome) {
        return new VoiceTranscription(outcome);
    }
}
