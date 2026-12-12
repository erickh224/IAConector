namespace IAConector.Abstractions.Chat;

public interface IChatProgressReporter {
    ChatChannel Channel { get; }

    Task<string?> StartAsync(string conversationId, string text, CancellationToken cancellationToken = default);

    Task UpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default);

    Task<string?> StartUnlessThrottledAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
        return StartAsync(conversationId, text, cancellationToken);
    }

    async Task<bool> UpdateUnlessThrottledAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
        await UpdateAsync(conversationId, messageHandle, text, cancellationToken);
        return true;
    }
}
