namespace IAConector.Abstractions.Ai;

public sealed class ClaudeRequest {
    public string? SystemPrompt { get; init; }

    public IReadOnlyList<ClaudeMessage> Messages { get; init; } = [];

    public int MaxTokens { get; init; } = 8192;

    public string? Effort { get; init; }

    public string? Model { get; init; }

    public IReadOnlyList<ClaudeMcpServer> McpServers { get; init; } = [];

    public bool CacheSystemPrompt { get; init; } = true;

    public static ClaudeRequest FromPrompt(string systemPrompt, string userText, int maxTokens = 8192) {
        return new ClaudeRequest {
            SystemPrompt = systemPrompt,
            MaxTokens = maxTokens,
            Messages = [ClaudeMessage.FromText(ClaudeRoles.User, userText)]
        };
    }
}
