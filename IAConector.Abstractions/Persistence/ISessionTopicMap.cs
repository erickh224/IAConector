namespace IAConector.Abstractions.Persistence;

public enum SessionTopicState {
    /// <summary>El tema existe y recibe los avisos de la sesión.</summary>
    Open,

    /// <summary>La sesión se cerró y el bot cerró su tema; se reabre si la terminal vuelve.</summary>
    Closed,

    /// <summary>Alguien borró el tema a mano con la sesión viva; se recrea una vez, con la próxima actividad de la sesión.</summary>
    DeletedByUser,

    /// <summary>Lo borraron otra vez después de recrearlo: la sesión queda sin tema ni avisos hasta que se cierre.</summary>
    Silenced
}

/// <summary>
/// Tema de un chat asociado a una sesión de herdr. La identidad es la terminal (<see cref="TerminalId"/>):
/// herdr recicla los pane_id, así que el pane solo dice dónde está la sesión ahora. Sin terminal (herdr
/// antiguo o temas creados antes de guardarla), la identidad es el pane.
/// </summary>
public sealed record SessionTopicLink(string PaneId, long ThreadId, string Name, SessionTopicState State, bool RecreatedAfterDeletion = false, string TerminalId = "") {
    public bool IsOpen => State == SessionTopicState.Open;

    public string Key => TerminalId.Length > 0 ? TerminalId : PaneId;

    /// <summary>Estado tras descubrir que el tema ya no existe: la primera vez se recreará; si ya se recreó, se silencia.</summary>
    public SessionTopicLink AsDeletedByUser() {
        return this with { State = RecreatedAfterDeletion ? SessionTopicState.Silenced : SessionTopicState.DeletedByUser };
    }
}

/// <summary>Mapa persistente tema ↔ sesión de herdr de un chat con temas.</summary>
public interface ISessionTopicMap {
    /// <summary>Todos los temas del chat, abiertos y cerrados.</summary>
    Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default);

    /// <summary>El tema de la sesión: por su terminal y, si no hay uno así, el de su pane guardado sin terminal.</summary>
    Task<SessionTopicLink?> FindBySessionAsync(string channel, string chatId, string terminalId, string paneId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Crea o actualiza el tema de la sesión. Busca la fila por terminal, después por tema (una sesión que se
    /// reconoce tras reiniciar herdr conserva su tema) y por último por pane sin terminal.
    /// </summary>
    Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);

    /// <summary>Olvida el tema (ya no existe en el chat): si la sesión vuelve, tendrá uno nuevo.</summary>
    Task RemoveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);
}
