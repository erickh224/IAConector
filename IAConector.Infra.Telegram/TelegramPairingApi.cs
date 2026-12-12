using System.Globalization;
using IAConector.Abstractions.Pairing;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public sealed class TelegramPairingApi : ITelegramPairingApi {

    private readonly ITelegramBotApi _botApi;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private TelegramBotUser? _bot;

    public TelegramPairingApi(ITelegramBotApi botApi, IOptionsMonitor<TelegramOptions> options) {
        _botApi = botApi;
        _options = options;
    }

    public bool IsAvailable => _options.CurrentValue is { Enabled: true } options && !string.IsNullOrWhiteSpace(options.BotToken);

    public async Task<string?> GetBotUsernameAsync(CancellationToken cancellationToken = default) {
        return (await BotAsync(cancellationToken)).Username ?? _options.CurrentValue.BotUsername?.TrimStart('@');
    }

    public async Task<TelegramPairingChat?> GetChatAsync(long chatId, CancellationToken cancellationToken = default) {
        var chat = await _botApi.GetChatAsync(Id(chatId), cancellationToken);
        return new TelegramPairingChat(chat.Id, chat.Type, chat.Title, chat.IsForum, chat.MigratedToChatId);
    }

    public async Task<TelegramPairingRights?> GetBotRightsAsync(long chatId, CancellationToken cancellationToken = default) {
        var bot = await BotAsync(cancellationToken);
        var member = await _botApi.GetChatMemberAsync(Id(chatId), bot.Id, cancellationToken);
        return new TelegramPairingRights(member.Status, member.CanManageTopics, member.CanDeleteMessages);
    }

    public Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default) {
        return _botApi.SendTextAsync(Id(chatId), null, text, null, cancellationToken: cancellationToken);
    }

    private async Task<TelegramBotUser> BotAsync(CancellationToken cancellationToken) {
        return _bot ??= await _botApi.GetMeAsync(cancellationToken);
    }

    private static string Id(long chatId) {
        return chatId.ToString(CultureInfo.InvariantCulture);
    }
}
