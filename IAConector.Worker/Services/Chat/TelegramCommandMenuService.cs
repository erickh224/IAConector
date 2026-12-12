using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Options;
using IAConector.Infra.Telegram;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Services.Chat;

/// <summary>
/// Publica una vez, al arrancar, el menú «/» del bot con los comandos de <see cref="BotCommandCatalog"/>. Cada owner de
/// Telegram tiene el suyo en su chat privado, con los comandos de owner.
/// </summary>
public sealed class TelegramCommandMenuService : BackgroundService {

    private readonly TelegramCommandMenuPublisher _publisher;
    private readonly IOptionsMonitor<ChatAccessOptions> _accessOptions;

    public TelegramCommandMenuService(TelegramCommandMenuPublisher publisher, IOptionsMonitor<ChatAccessOptions> accessOptions) {
        _publisher = publisher;
        _accessOptions = accessOptions;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        try {
            var owners = _accessOptions.CurrentValue.Enabled ? _accessOptions.CurrentValue.TelegramOwnerIds() : [];
            await _publisher.PublishAsync(
                ToTelegram(BotCommandCatalog.Menu(BotCommandPlace.General)),
                ToTelegram(BotCommandCatalog.ForumMenu()),
                ToTelegram(BotCommandCatalog.Menu(BotCommandPlace.General, forOwner: true)),
                owners,
                stoppingToken);
        } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
        }
    }

    private static IReadOnlyList<TelegramBotCommand> ToTelegram(IReadOnlyList<(string Command, string Description)> menu) {
        return menu.Select(c => new TelegramBotCommand(c.Command, c.Description)).ToList();
    }
}
