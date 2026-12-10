using IAConector.Abstractions.Chat;

namespace IAConector.Infra.Telegram;

public sealed class TelegramTopicGateway : IChatTopicGateway {

    /// <summary>Límite de Telegram para el nombre de un tema.</summary>
    public const int MaxNameLength = 128;

    private readonly ITelegramBotApi _botApi;

    public TelegramTopicGateway(ITelegramBotApi botApi) {
        _botApi = botApi;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public Task<long> CreateTopicAsync(string chatId, string name, CancellationToken cancellationToken = default) {
        return _botApi.CreateForumTopicAsync(chatId, Fit(name), cancellationToken);
    }

    public Task RenameTopicAsync(ChatAddress topic, string name, CancellationToken cancellationToken = default) {
        return _botApi.EditForumTopicAsync(topic.ChatId, RequireThread(topic), Fit(name), cancellationToken);
    }

    public Task CloseTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        return _botApi.CloseForumTopicAsync(topic.ChatId, RequireThread(topic), cancellationToken);
    }

    public Task ReopenTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        return _botApi.ReopenForumTopicAsync(topic.ChatId, RequireThread(topic), cancellationToken);
    }

    public Task DeleteTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        return _botApi.DeleteForumTopicAsync(topic.ChatId, RequireThread(topic), cancellationToken);
    }

    private static long RequireThread(ChatAddress topic) {
        return topic.ThreadId ?? throw new ArgumentException("La dirección no es un tema: falta el id del tema.", nameof(topic));
    }

    private static string Fit(string name) {
        var trimmed = name.Trim();
        return trimmed.Length <= MaxNameLength ? trimmed : trimmed[..(MaxNameLength - 1)].TrimEnd() + "…";
    }
}
