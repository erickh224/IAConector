namespace IAConector.Infra.Telegram;

public sealed record TelegramInlineButton(string Text, string? CallbackData, string? Url = null);

public sealed record TelegramBotCommand(string Command, string Description);
