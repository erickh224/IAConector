using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Persistence;

/// <summary>Un job tomado de la cola, listo para procesar.</summary>
public sealed class ClaimedAgentJob {
    public required Guid Id { get; init; }
    public required InboundChatMessage Message { get; init; }
    public required int Attempts { get; init; }
    public required int MaxAttempts { get; init; }
}

/// <summary>
/// Cola durable de mensajes entrantes. El claim es atómico a nivel de fila (transacción +
/// <c>FOR UPDATE SKIP LOCKED</c>), así que sirve aunque corra más de un worker a la vez.
/// </summary>
public interface IAgentJobQueue {
    Task<Guid> EnqueueAsync(InboundChatMessage message, int maxAttempts = 3, CancellationToken cancellationToken = default);

    /// <summary>Reclama el próximo job en cola, si hay alguno. Null si no hay nada pendiente.</summary>
    Task<ClaimedAgentJob?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    /// <summary>
    /// Extiende el lease de un job que sigue corriendo, solo si todavía lo tiene <paramref name="workerId"/>. False si ya
    /// no es suyo (el reaper lo devolvió a la cola u otro worker lo tomó).
    /// </summary>
    Task<bool> RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default);

    /// <summary>Marca un intento fallido. Si quedan reintentos, vuelve a <c>queued</c>; si no, a <c>failed</c>.</summary>
    Task FailAsync(Guid jobId, string error, CancellationToken cancellationToken = default);

    /// <summary>
    /// Recupera jobs cuyo lease venció (worker caído a mitad de proceso). Se llama al arrancar
    /// y periódicamente. Devuelve cuántos se tocaron.
    /// </summary>
    Task<int> ReapExpiredLeasesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Al arrancar: los jobs que quedaron corriendo a nombre de un proceso anterior de esta misma máquina
    /// (<paramref name="machinePrefix"/>, sin <paramref name="currentProcessPrefix"/>) no tienen quién los
    /// termine. Vuelven a la cola (o fallan si agotaron los intentos) sin esperar a que venza el lease, para
    /// que no bloqueen su conversación. Devuelve cuántos se tocaron.
    /// </summary>
    Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default);
}
