using IAConector.Application.Modules.Identity.Dtos;
using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.Identity;

public interface IChatAccessAppService {
    /// <summary>
    /// Decide si un mensaje entrante puede ser atendido. Común a todos los canales.
    /// Si autoriza, publica el remitente en <see cref="Domain.Services.Security.ICurrentChatUser"/>.
    /// </summary>
    Task<ChatAccessDecision> AuthorizeAsync(InboundChatMessage message, CancellationToken cancellationToken = default);

    /// <summary>Siembra owners y conversaciones declarados en configuración. Idempotente; se llama al arrancar.</summary>
    Task BootstrapAsync(CancellationToken cancellationToken = default);
}
