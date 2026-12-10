namespace IAConector.Domain.Tools;

/// <summary>
/// Literales que dependen del nombre del servicio: header de la API key, logs y APM.
/// </summary>
public static class ServiceInfo {
    public const string ServiceName = "IAConector";

    public const string ApiProjectFolder = "IAConector.Api";

    public const string ApiKeyHeaderName = "X-API-KEY-IAConector";

    public const string HealthCheckDisplayName = "Api IAConector.Backend";

    public const string SerilogApplicationName = "api IAConector";

    public const string ElasticApmServiceName = "IAConector-backend";

    public const string AmazonS3RoleSessionName = "IAConector";
}