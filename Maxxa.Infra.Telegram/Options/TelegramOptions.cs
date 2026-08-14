namespace Maxxa.Infra.Telegram.Options;

public sealed class TelegramOptions {
    public const string SectionName = "Telegram";

    public bool Enabled { get; set; }
    public string BotToken { get; set; } = string.Empty;
    public string? BotUsername { get; set; }
    public bool UsePolling { get; set; } = true;
    public int PollingTimeoutSeconds { get; set; } = 25;
    public string? WebhookSecretToken { get; set; }
    public bool ProcessAllPrivateChats { get; set; } = true;
    public bool RequireTriggerInGroups { get; set; } = true;
    public string ApiBaseUrl { get; set; } = "https://api.telegram.org";
}
