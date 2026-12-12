namespace IAConector.Infra.GoogleChat.Options;

public sealed class GoogleChatOptions {
    public const string SectionName = "GoogleChat";

    public bool Enabled { get; set; }
    public bool UseSynchronousReplies { get; set; } = true;

    public string? Audience { get; set; }
    public string? ServiceAccountJsonPath { get; set; }
    public string? ServiceAccountJson { get; set; }
}
