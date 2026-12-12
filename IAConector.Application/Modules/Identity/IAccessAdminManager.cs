using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;

namespace IAConector.Application.Modules.Identity;

/// <summary>/acceso: el owner ve quién usa el bot y aprueba, cambia el rol o bloquea, desde su chat privado.</summary>
public interface IAccessAdminManager {
    /// <param name="arguments">Vacío para todos; <c>pendientes</c> para las solicitudes sin aprobar.</param>
    Task<ChatCommandResult> ExecuteAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default);

    /// <summary>Un botón de <see cref="AccessButtons"/>. Quien aprieta ya pasó por el control de acceso.</summary>
    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}
