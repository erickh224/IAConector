using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

public interface IChatCommandManager {
    /// <summary>True si el texto es un comando del bot y no una pregunta para el modelo.</summary>
    bool IsCommand(string? text);

    /// <summary>Ejecuta el comando y devuelve la respuesta para el chat. Nunca llama al modelo.</summary>
    Task<string> ExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default);
}
