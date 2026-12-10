namespace IAConector.Infra.Anthropic.Options;

public sealed class AnthropicOptions {
    public const string SectionName = "Anthropic";

    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.anthropic.com";
    public string Model { get; set; } = "claude-sonnet-5";
    public string ApiVersion { get; set; } = "2023-06-01";

    /// <summary>
    /// Timeout del HttpClient. El default de .NET son 100s, insuficiente para turnos agénticos
    /// con herramientas: la request muere sola antes de que el modelo termine.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 600;

    public string ThinkingPrefixMismatchBehavior { get; set; } = "drop_block";
}
