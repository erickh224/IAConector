using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.SessionMedia;

public interface ISessionMediaSender {

    Task<int> SendReferencedFilesAsync(string answer, string? sessionFolder, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default);
}
