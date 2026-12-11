using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

/// <summary>Canales que mandan fotos y archivos como tales, con fotos agrupadas en un álbum (hoy, Telegram).</summary>
public interface IChatFileSender {
    ChatChannel Channel { get; }
    Task SendFilesAsync(OutboundChatFiles files, CancellationToken cancellationToken = default);
}
