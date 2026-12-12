using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Persistence;

/// <summary>Un job tomado de la cola, listo para procesar.</summary>
public sealed class ClaimedAgentJob {
    public required Guid Id { get; init; }
    public required InboundChatMessage Message { get; init; }
    public required int Attempts { get; init; }
    public required int MaxAttempts { get; init; }
}

public interface IAgentJobQueue {
    Task<Guid> EnqueueAsync(InboundChatMessage message, int maxAttempts = 3, CancellationToken cancellationToken = default);

    /// <summary>Reclama el próximo job en cola, si hay alguno. Null si no hay nada pendiente.</summary>
    Task<ClaimedAgentJob?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    Task<bool> RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    Task<bool> CompleteAsync(Guid jobId, string workerId, CancellationToken cancellationToken = default);

    Task<bool> FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken = default);

    Task<int> ReapExpiredLeasesAsync(string exceptLockedByPrefix, CancellationToken cancellationToken = default);

    /// <summary>
    /// Al arrancar: los jobs que quedaron corriendo a nombre de un proceso anterior de esta misma máquina
    /// (<paramref name="machinePrefix"/>, sin <paramref name="currentProcessPrefix"/>) no tienen quién los
    /// termine. Vuelven a la cola (o fallan si agotaron los intentos) sin esperar a que venza el lease, para
    /// que no bloqueen su conversación. Devuelve cuántos se tocaron.
    /// </summary>
    Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default);
}
