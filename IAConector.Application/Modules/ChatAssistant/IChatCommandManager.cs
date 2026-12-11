using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

/// <param name="Handled">False: no es un comando del bot en ese lugar y el mensaje sigue al asistente o al agente.</param>
/// <param name="Reply">Lo que hay que contestar; null si el comando ya respondió por su cuenta (botones, reacción).</param>
/// <param name="Keyboard">Botones en filas para acompañar la respuesta; donde el canal no los tiene, va solo el texto.</param>
public sealed record ChatCommandResult(bool Handled, string? Reply, IReadOnlyList<IReadOnlyList<ChatButton>>? Keyboard = null) {
    public static readonly ChatCommandResult NotCommand = new(false, null);
    public static readonly ChatCommandResult AlreadyAnswered = new(true, null);

    public static ChatCommandResult Text(string reply) => new(true, reply);

    public static ChatCommandResult WithButtons(string reply, IReadOnlyList<IReadOnlyList<ChatButton>> keyboard) => new(true, reply, keyboard);
}

/// <param name="Ack">Aviso breve sobre el botón apretado.</param>
/// <param name="ReplacementText">Si está, reemplaza el texto del mensaje del botón y le quita los botones.</param>
public sealed record ChatButtonOutcome(string? Ack, string? ReplacementText);

public interface IChatCommandManager {
    /// <summary>Ejecuta el comando del bot que trae el mensaje, si lo es en ese lugar (General o el tema de una sesión). Nunca llama al modelo.</summary>
    Task<ChatCommandResult> TryExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default);

    /// <summary>Un botón de comando apretado. <paramref name="presser"/> es el botón visto como mensaje de quien lo apretó, ya autorizado.</summary>
    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
