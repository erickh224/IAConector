using Maxxa.Infra.Telegram;
using Maxxa.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Chat;

public sealed class TelegramPollingHostedService : BackgroundService {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly ChatWebhookBackgroundProcessor _backgroundProcessor;
    private readonly ILogger<TelegramPollingHostedService> _logger;

    public TelegramPollingHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramOptions> options,
        ChatWebhookBackgroundProcessor backgroundProcessor,
        ILogger<TelegramPollingHostedService> logger) {
        _scopeFactory = scopeFactory;
        _options = options;
        _backgroundProcessor = backgroundProcessor;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            var options = _options.CurrentValue;
            if(!options.Enabled || !options.UsePolling || string.IsNullOrWhiteSpace(options.BotToken)) {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            try {
                await RunPollingLoopAsync(stoppingToken);
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Telegram polling loop crashed; retrying in 5s.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task RunPollingLoopAsync(CancellationToken stoppingToken) {
        using var scope = _scopeFactory.CreateScope();
        var botApi = scope.ServiceProvider.GetRequiredService<TelegramBotApi>();
        var options = _options.CurrentValue;

        await botApi.DeleteWebhookAsync(stoppingToken);
        _logger.LogInformation("Telegram polling started.");

        long offset = 0;
        while(!stoppingToken.IsCancellationRequested) {
            options = _options.CurrentValue;
            if(!options.Enabled || !options.UsePolling) {
                _logger.LogInformation("Telegram polling stopped by configuration.");
                return;
            }

            var timeout = Math.Clamp(options.PollingTimeoutSeconds, 1, 50);
            IReadOnlyList<System.Text.Json.JsonElement> updates;
            try {
                updates = await botApi.GetUpdatesAsync(offset, timeout, stoppingToken);
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                _logger.LogWarning(ex, "Telegram getUpdates failed; retrying.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                continue;
            }

            foreach(var update in updates) {
                if(update.TryGetProperty("update_id", out var updateIdProp) && updateIdProp.TryGetInt64(out var updateId)) {
                    offset = Math.Max(offset, updateId + 1);
                }

                var message = TelegramUpdateParser.TryParseUpdate(update, options);
                if(message != null) {
                    await _backgroundProcessor.EnqueueAsync(message, stoppingToken);
                }
            }
        }
    }
}
