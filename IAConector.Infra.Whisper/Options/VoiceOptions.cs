namespace IAConector.Infra.Whisper.Options;

public sealed class VoiceOptions {
    public const string SectionName = "Voice";

    public bool Enabled { get; set; } = true;

    public string Model { get; set; } = "small";

    public string Language { get; set; } = "es";

    public string ModelPath { get; set; } = string.Empty;

    public int MaxSeconds { get; set; } = 300;
}
