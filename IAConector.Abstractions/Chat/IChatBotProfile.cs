namespace IAConector.Abstractions.Chat;

public interface IChatBotProfile {
    Task<string?> GetDisplayNameAsync(CancellationToken cancellationToken = default);
}
