using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

/// <param name="Handled">False: no es un comando del bot en ese lugar y el mensaje sigue al asistente o al agente.</param>
/// <param name="Reply">Lo que hay que contestar; null si el comando ya respondió por su cuenta (botones, reacción).</param>
public sealed record ChatCommandResult(bool Handled, string? Reply) {
    public static readonly ChatCommandResult NotCommand = new(false, null);
    public static readonly ChatCommandResult AlreadyAnswered = new(true, null);

    public static ChatCommandResult Text(string reply) => new(true, reply);
}

public interface IChatCommandManager {
    /// <summary>Ejecuta el comando del bot que trae el mensaje, si lo es en ese lugar (General o el tema de una sesión). Nunca llama al modelo.</summary>
    Task<ChatCommandResult> TryExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}
