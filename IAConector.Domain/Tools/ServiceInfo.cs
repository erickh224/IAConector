namespace IAConector.Domain.Tools;

/// <summary>
/// Identidad del microservicio. Al generar con <c>dotnet new maxxa-basic -n {Nombre}</c>,
/// el token <c>IAConector</c> se reemplaza en todo el proyecto, incluida esta clase.
/// </summary>
public static class ServiceInfo {
    public const string ServiceName = "IAConector";

    public const string ApiProjectFolder = "IAConector.Api";

    public const string ApiKeyHeaderName = "X-API-KEY-MAXXA-IAConector-BACKEND";

    public const string HealthCheckDisplayName = "Api IAConector.Backend";

    public const string SerilogApplicationName = "api IAConector";

    public const string ElasticApmServiceName = "IAConector-backend";

    public const string AmazonS3RoleSessionName = "IAConector";
}