namespace IAConector.Application.Options;

public sealed class AgentJobProcessorOptions {
    public const string SectionName = "AgentJobProcessor";

    /// <summary>Espera entre polls cuando no hay jobs pendientes.</summary>
    public int PollingIntervalSeconds { get; set; } = 2;

    /// <summary>Duración del lease de un job tomado. Se renueva cada tercio mientras el turno corre: solo fija cuánto tarda en volver a la cola el job de un worker caído.</summary>
    public int LeaseDurationMinutes { get; set; } = 15;

    /// <summary>Cada cuántos polls sin trabajo se corre el reaper de leases vencidos (además de al arrancar).</summary>
    public int ReapEveryNEmptyPolls { get; set; } = 30;

    /// <summary>Jobs en paralelo, cada uno de una conversación (chat o tema) distinta. 1 vuelve al procesamiento secuencial.</summary>
    public int MaxConcurrency { get; set; } = 4;
}
