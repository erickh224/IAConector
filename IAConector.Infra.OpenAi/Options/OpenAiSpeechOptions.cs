namespace IAConector.Infra.OpenAi.Options;

public sealed class OpenAiSpeechOptions {
    public const string SectionName = "OpenAiSpeech";

    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.openai.com";
    public string Model { get; set; } = "gpt-4o-mini-transcribe";
    public int TimeoutSeconds { get; set; } = 120;
}
