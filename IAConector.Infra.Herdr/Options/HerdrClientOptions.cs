namespace IAConector.Infra.Herdr.Options;

public sealed class HerdrClientOptions {
    public const string SectionName = "Herdr";

    public string ExecutablePath { get; set; } = "herdr";

    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Cuánto se comparte un listado de herdr (agentes, pestañas, workspaces) entre quienes lo piden, en milisegundos.
    /// Cualquier escritura lo invalida antes. 0 lo apaga: cada pedido consulta a herdr.
    /// </summary>
    public int ListCacheMilliseconds { get; set; } = 1500;
}
