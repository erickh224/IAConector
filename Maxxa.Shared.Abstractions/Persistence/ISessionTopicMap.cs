namespace Maxxa.Shared.Abstractions.Persistence;

public enum SessionTopicState {
    /// <summary>El tema existe y recibe los avisos de la sesión.</summary>
    Open,

    /// <summary>La sesión se cerró y el bot cerró su tema; se reabre si el pane vuelve.</summary>
    Closed,

    /// <summary>Alguien borró el tema a mano con la sesión viva; se recrea una vez, con la próxima actividad de la sesión.</summary>
    DeletedByUser,

    /// <summary>Lo borraron otra vez después de recrearlo: la sesión queda sin tema ni avisos hasta que se cierre.</summary>
    Silenced
}

/// <summary>Tema de un chat asociado a una sesión de herdr, identificada por su pane_id.</summary>
public sealed record SessionTopicLink(string PaneId, long ThreadId, string Name, SessionTopicState State, bool RecreatedAfterDeletion = false) {
    public bool IsOpen => State == SessionTopicState.Open;

    /// <summary>Estado tras descubrir que el tema ya no existe: la primera vez se recreará; si ya se recreó, se silencia.</summary>
    public SessionTopicLink AsDeletedByUser() {
        return this with { State = RecreatedAfterDeletion ? SessionTopicState.Silenced : SessionTopicState.DeletedByUser };
    }
}

/// <summary>Mapa persistente tema ↔ sesión (pane_id) de un chat con temas.</summary>
public interface ISessionTopicMap {
    /// <summary>Todos los temas del chat, abiertos y cerrados.</summary>
    Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByPaneAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza el tema del pane (uno por pane y chat).</summary>
    Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);

    /// <summary>Olvida el tema del pane (ya no existe en el chat): si el pane vuelve, tendrá uno nuevo.</summary>
    Task RemoveAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default);
}
