namespace IAConector.Abstractions.Herdr;

public interface IHerdrClient {
    Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrTab>> ListTabsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrWorkspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default);

    Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default);

    Task PromptAsync(string paneId, string text, CancellationToken cancellationToken = default);

    Task SendKeysAsync(string paneId, IReadOnlyList<string> keys, CancellationToken cancellationToken = default);

    /// <summary>
    /// Escribe texto literal en el panel sin enviarlo: no agrega Enter, y cada salto de línea (con los espacios que lo
    /// rodean) pasa a ser un espacio, porque en la terminal un salto de línea enviaría el texto. El tabulador también
    /// pasa a espacio y se quitan los demás caracteres de control (ESC, Ctrl+C, etc.), que la terminal tomaría como
    /// teclas: una secuencia de escape podría cambiar el modo de permisos, interrumpir al agente o enviar el texto.
    /// Si no queda texto visible, lanza ArgumentException sin llamar a herdr.
    /// </summary>
    Task SendTextAsync(string paneId, string text, CancellationToken cancellationToken = default);

    Task<string> CreateTabAsync(string workspaceId, string cwd, string label, CancellationToken cancellationToken = default);

    Task StartAgentAsync(string paneId, string name, CancellationToken cancellationToken = default);

    Task CloseTabAsync(string tabId, CancellationToken cancellationToken = default);
}
