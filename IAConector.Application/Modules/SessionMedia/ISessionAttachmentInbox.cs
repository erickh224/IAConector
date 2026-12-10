using IAConector.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.SessionMedia;

/// <summary>Archivos que el usuario manda en el tema de una sesión: se guardan en disco y al agente le llega la ruta.</summary>
public interface ISessionAttachmentInbox {

    /// <summary>
    /// Baja los adjuntos, los guarda y se los pasa a la sesión como un prompt con sus rutas. Devuelve la respuesta para
    /// el chat, o null si el mensaje es parte de un álbum: el álbum se entrega junto y responde solo al terminar.
    /// </summary>
    Task<string?> AcceptAsync(InboundChatMessage message, string sessionSelector, CancellationToken cancellationToken = default);
}
