namespace IAConector.Abstractions.Ai;

public interface IClaudeClient {
    bool IsConfigured { get; }

    Task<ClaudeResponse> CompleteAsync(ClaudeRequest request, CancellationToken cancellationToken = default);

    Task<ClaudeResponse> CompleteWithToolsAsync(
        ClaudeRequest request,
        IReadOnlyList<ClaudeToolDefinition> tools,
        Func<ClaudeToolCall, CancellationToken, Task<string>> executeToolAsync,
        int maxToolRounds = 6,
        CancellationToken cancellationToken = default);
}
