namespace Maxxa.Shared.Abstractions.Persistence;

/// <summary>Tema de un chat asociado a una sesión de herdr, identificada por su pane_id.</summary>
public sealed record SessionTopicLink(string PaneId, long ThreadId, string Name, bool IsOpen);

/// <summary>Mapa persistente tema ↔ sesión (pane_id) de un chat con temas.</summary>
public interface ISessionTopicMap {
    /// <summary>Todos los temas del chat, abiertos y cerrados.</summary>
    Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByPaneAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza el tema del pane (uno por pane y chat).</summary>
    Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);
}
