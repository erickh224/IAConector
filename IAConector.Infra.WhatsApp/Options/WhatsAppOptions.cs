namespace IAConector.Infra.WhatsApp.Options;

public sealed class WhatsAppOptions {
    public const string SectionName = "WhatsApp";

    public bool Enabled { get; set; }
    public string AccessToken { get; set; } = string.Empty;
    public string PhoneNumberId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public string VerifyToken { get; set; } = string.Empty;
    public string GraphApiVersion { get; set; } = "v21.0";
}
