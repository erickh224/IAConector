using IAConector.Application.Modules.ChatCommands;
using IAConector.Infra.Telegram;

namespace IAConector.Api.Services.Chat;

/// <summary>Publica una vez, al arrancar, el menú «/» del bot con los comandos de <see cref="BotCommandCatalog"/>.</summary>
public sealed class TelegramCommandMenuService : BackgroundService {

    private readonly TelegramCommandMenuPublisher _publisher;

    public TelegramCommandMenuService(TelegramCommandMenuPublisher publisher) {
        _publisher = publisher;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        try {
            await _publisher.PublishAsync(Menu(BotCommandPlace.General), Menu(BotCommandPlace.Both), stoppingToken);
        } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
        }
    }

    private static IReadOnlyList<TelegramBotCommand> Menu(BotCommandPlace place) {
        return BotCommandCatalog.Menu(place).Select(c => new TelegramBotCommand(c.Command, c.Description)).ToList();
    }
}
