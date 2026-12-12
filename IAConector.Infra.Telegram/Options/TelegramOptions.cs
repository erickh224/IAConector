namespace IAConector.Infra.Telegram.Options;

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

    /// <summary>Archivo donde se guarda el offset de getUpdates; vacío: telegram-offset en la carpeta local de IAConector (%LOCALAPPDATA%\IAConector en Windows, ~/Library/Application Support/IAConector en macOS, ~/.local/share/IAConector en Linux). Una ruta relativa se toma desde esa carpeta.</summary>
    public string UpdateOffsetPath { get; set; } = string.Empty;

    /// <summary>Mensajes por minuto que se le mandan a un mismo grupo (Telegram corta a ~20). 0 lo desactiva. Los chats privados no se limitan.</summary>
    public int GroupMessagesPerMinute { get; set; } = 20;

    /// <summary>Reintentos ante un 429 de Telegram, esperando el retry_after que indica.</summary>
    public int MaxRateLimitRetries { get; set; } = 3;

    /// <summary>Si Telegram pide esperar más que esto, no se reintenta y el envío falla.</summary>
    public int MaxRateLimitWaitSeconds { get; set; } = 60;
}
