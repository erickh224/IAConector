namespace IAConector.Infra.GoogleChat.Options;

public sealed class GoogleChatOptions {
    public const string SectionName = "GoogleChat";

    public bool Enabled { get; set; }
    public bool UseSynchronousReplies { get; set; } = true;

    /// <summary>
    /// Lo mismo que «Authentication Audience» en la configuración de la app de Chat: la URL del endpoint
    /// (https://…/api/v1/webhooks/google-chat) o el número del proyecto. Obligatorio: sin él se rechaza todo request.
    /// </summary>
    public string? Audience { get; set; }
    public string? ServiceAccountJsonPath { get; set; }
    public string? ServiceAccountJson { get; set; }
}
