namespace IAConector.Abstractions.Ai;

public static class ClaudeRoles {
    public const string User = "user";
    public const string Assistant = "assistant";
}

public sealed class ClaudeMessage {
    public string Role { get; init; } = ClaudeRoles.User;

    public IReadOnlyList<ClaudeContentPart> Content { get; init; } = [];

    public string? RawContentJson { get; init; }

    public static ClaudeMessage FromText(string role, string text) {
        return new ClaudeMessage {
            Role = role,
            Content = [new ClaudeContentPart { Text = text }]
        };
    }

    public static ClaudeMessage FromRaw(string role, string rawContentJson) {
        return new ClaudeMessage {
            Role = role,
            RawContentJson = rawContentJson
        };
    }
}
