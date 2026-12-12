namespace IAConector.Domain.Tools;

/// <summary>
/// Literales que dependen del nombre del servicio: logs y APM.
/// </summary>
public static class ServiceInfo {
    public const string ServiceName = "IAConector";

    public const string SerilogApplicationName = "api IAConector";

    public const string ElasticApmServiceName = "IAConector-backend";
}
