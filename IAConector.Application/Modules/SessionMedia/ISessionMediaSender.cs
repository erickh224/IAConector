using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.SessionMedia;

/// <summary>Imágenes y PDF que menciona la respuesta de un agente, mandados como archivos después del texto.</summary>
public interface ISessionMediaSender {

    /// <summary>
    /// Busca en <paramref name="answer"/> rutas absolutas o relativas a <paramref name="sessionFolder"/> de imágenes y PDF
    /// que existan dentro de Herdr:AllowedRootPath o de la carpeta de la sesión, y las manda en silencio. Nunca falla por
    /// un archivo: devuelve cuántos salieron.
    /// </summary>
    Task<int> SendReferencedFilesAsync(string answer, string? sessionFolder, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default);
}
