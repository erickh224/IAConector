namespace IAConector.Abstractions.Chat.Models;

public sealed class ChatUser {
    public string Id { get; init; } = null!;
    public string? DisplayName { get; init; }

    /// <summary>El @usuario sin la arroba, si el canal lo tiene. Puede cambiar: nunca sirve para autorizar.</summary>
    public string? Username { get; init; }
}
