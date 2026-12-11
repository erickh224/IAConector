using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrActivityMonitor {
    Task TickAsync(CancellationToken cancellationToken = default);

    /// <param name="conversationId">Dónde se apretó el botón: «Ver» muestra las líneas que fijó /monitor ahí.</param>
    Task<HerdrActivityButtonOutcome> HandleButtonAsync(string callbackData, ChatChannel channel, string fromUserId, string? conversationId = null, CancellationToken cancellationToken = default);
}
