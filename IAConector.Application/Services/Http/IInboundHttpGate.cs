namespace IAConector.Application.Services.Http;

/// <summary>
/// Abre el puerto HTTP de entrada solo mientras algo lo necesita. Los webhooks lo tienen abierto siempre; una conexión
/// OAuth de MCP lo pide hasta que llega su callback o vence.
/// </summary>
public interface IInboundHttpGate {
    /// <summary>Lo deja escuchando hasta <paramref name="duration"/> o hasta <see cref="Release"/>. False si no se pudo abrir.</summary>
    Task<bool> HoldAsync(string key, TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>Ya no hace falta para <paramref name="key"/>; si nada más lo usa, se cierra tras un margen corto.</summary>
    void Release(string key);
}
