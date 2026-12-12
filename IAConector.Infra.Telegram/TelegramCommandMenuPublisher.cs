using IAConector.Abstractions.Chat;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// Publica el menú «/» del bot al arrancar: uno para todos los chats (el privado), otro para el chat privado de cada
/// owner (scope de chat, con sus comandos de owner) y, en modo Forum, otro para el grupo de temas. Si Telegram falla se reintenta unas veces; sin menú el bot funciona igual, así que al final solo
/// se avisa en el log.
/// </summary>
public sealed class TelegramCommandMenuPublisher {

    public const int MaxAttempts = 3;

    private readonly ITelegramBotApi _botApi;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TelegramCommandMenuPublisher> _logger;

    public TelegramCommandMenuPublisher(
        ITelegramBotApi botApi,
        IOptionsMonitor<TelegramOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        TimeProvider timeProvider,
        ILogger<TelegramCommandMenuPublisher> logger) {
        _botApi = botApi;
        _options = options;
        _forumOptions = forumOptions;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <returns>True si quedó publicado todo lo que correspondía.</returns>
    public async Task<bool> PublishAsync(IReadOnlyList<TelegramBotCommand> privateMenu, IReadOnlyList<TelegramBotCommand> forumMenu, IReadOnlyList<TelegramBotCommand> ownerMenu, IReadOnlyList<string> ownerChatIds, CancellationToken cancellationToken) {
        var options = _options.CurrentValue;
        if(!options.Enabled || string.IsNullOrWhiteSpace(options.BotToken)) {
            return false;
        }

        var published = await PublishWithRetriesAsync(privateMenu, null, cancellationToken);
        var forum = _forumOptions.CurrentValue;
        if(forum.IsForumEnabled) {
            published &= await PublishWithRetriesAsync(forumMenu, forum.ForumChatId, cancellationToken);
        }

        foreach(var ownerChatId in ownerChatIds) {
            published &= await PublishWithRetriesAsync(ownerMenu, ownerChatId, cancellationToken);
        }

        return published;
    }

    private async Task<bool> PublishWithRetriesAsync(IReadOnlyList<TelegramBotCommand> menu, string? chatId, CancellationToken cancellationToken) {
        for(var attempt = 1; attempt <= MaxAttempts; attempt++) {
            try {
                await _botApi.SetMyCommandsAsync(menu, chatId, cancellationToken);
                _logger.LogInformation("Menú de comandos publicado en Telegram ({Scope}): {Count} comandos.", chatId ?? "todos los chats", menu.Count);
                return true;
            } catch(Exception ex) when(ex is HttpRequestException or InvalidOperationException or TaskCanceledException && !cancellationToken.IsCancellationRequested) {
                _logger.LogWarning("No pude publicar el menú de comandos ({Scope}), intento {Attempt} de {Max}: {Error}", chatId ?? "todos los chats", attempt, MaxAttempts, ex.Message);
                if(attempt < MaxAttempts) {
                    await Task.Delay(RetryDelay, _timeProvider, cancellationToken);
                }
            }
        }

        return false;
    }
}
