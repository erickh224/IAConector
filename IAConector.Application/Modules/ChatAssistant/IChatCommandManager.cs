using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

public sealed record ChatCommandResult(bool Handled, string? Reply, IReadOnlyList<IReadOnlyList<ChatButton>>? Keyboard = null) {
    public static readonly ChatCommandResult NotCommand = new(false, null);
    public static readonly ChatCommandResult AlreadyAnswered = new(true, null);

    public static ChatCommandResult Text(string reply) => new(true, reply);

    public static ChatCommandResult WithButtons(string reply, IReadOnlyList<IReadOnlyList<ChatButton>> keyboard) => new(true, reply, keyboard);
}

public sealed record ChatButtonOutcome(string? Ack, string? ReplacementText, IReadOnlyList<ChatButton>? ReplacementButtons = null);

public interface IChatCommandManager {
    Task<ChatCommandResult> TryExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default);

    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
