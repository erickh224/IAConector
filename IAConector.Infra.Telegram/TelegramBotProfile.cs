using IAConector.Abstractions.Chat;

namespace IAConector.Infra.Telegram;

public sealed class TelegramBotProfile : IChatBotProfile {

    private readonly ITelegramBotApi _botApi;

    public TelegramBotProfile(ITelegramBotApi botApi) {
        _botApi = botApi;
    }

    public async Task<string?> GetDisplayNameAsync(CancellationToken cancellationToken = default) {
        if(!_botApi.IsConfigured) {
            return null;
        }

        var bot = await _botApi.GetMeAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(bot.FirstName) ? null : bot.FirstName.Trim();
    }
}
