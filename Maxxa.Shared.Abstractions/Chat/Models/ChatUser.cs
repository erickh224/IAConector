namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class ChatUser {
    public string Id { get; init; } = null!;
    public string? DisplayName { get; init; }
}
