namespace IAConector.Infra.Telegram;

/// <summary>Botón inline: con <see cref="Url"/> abre el enlace; si no, manda <see cref="CallbackData"/>.</summary>
public sealed record TelegramInlineButton(string Text, string? CallbackData, string? Url = null);

/// <summary>Un comando del menú «/» del bot: nombre sin barra (a-z, 0-9, _) y descripción corta.</summary>
public sealed record TelegramBotCommand(string Command, string Description);
