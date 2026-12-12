namespace IAConector.Infra.EntityFramework;

public sealed class DatabaseOptions {
    public const string SectionName = "Database";

    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Pone en el log de EF los valores de los parámetros (textos de mensajes, tokens cifrados). Solo para depurar en
    /// tu máquina; <c>false</c> por defecto.
    /// </summary>
    public bool EnableSensitiveDataLogging { get; set; }
}
