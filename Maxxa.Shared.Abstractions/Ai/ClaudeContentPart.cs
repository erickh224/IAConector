namespace Maxxa.Shared.Abstractions.Ai;

public sealed class ClaudeContentPart {
    public string? Text { get; init; }
    public byte[]? MediaBytes { get; init; }
    public string? MediaMimeType { get; init; }
}
