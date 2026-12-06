using IAConector.Application.Services.Approvals;
using Maxxa.Infra.Telegram;
using Maxxa.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Chat;

public sealed class TelegramPollingHostedService : BackgroundService {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly ChatWebhookBackgroundProcessor _backgroundProcessor;
    private readonly IApprovalGate _approvalGate;
    private readonly ILogger<TelegramPollingHostedService> _logger;

    public TelegramPollingHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramOptions> options,
        ChatWebhookBackgroundProcessor backgroundProcessor,
        IApprovalGate approvalGate,
        ILogger<TelegramPollingHostedService> logger) {
        _scopeFactory = scopeFactory;
        _options = options;
        _backgroundProcessor = backgroundProcessor;
        _approvalGate = approvalGate;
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

    /// <summary>
    /// Un botón de aprobación apretado. No pasa por el pipeline normal de mensajes: sólo resuelve el
    /// <see cref="IApprovalGate"/> que está bloqueado esperando esta decisión, apaga el "cargando…"
    /// del botón, y edita el mensaje para que no quede ahí invitando a apretarlo de nuevo.
    /// </summary>
    private async Task HandleCallbackQueryAsync(TelegramBotApi botApi, TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        if(!callback.Data.StartsWith(TelegramOutboundClient.ApprovalCallbackPrefix, StringComparison.Ordinal)) {
            await botApi.AnswerCallbackQueryAsync(callback.Id, cancellationToken: cancellationToken);
            return;
        }

        var parts = callback.Data[TelegramOutboundClient.ApprovalCallbackPrefix.Length..].Split(':', 2);
        if(parts.Length != 2 || !Guid.TryParse(parts[1], out var approvalId)) {
            _logger.LogWarning("callback_data de aprobación mal formado: {Data}", callback.Data);
            await botApi.AnswerCallbackQueryAsync(callback.Id, "Botón inválido.", cancellationToken);
            return;
        }

        var approved = parts[0] == "approve";
        var resolved = _approvalGate.TryResolve(approvalId, approved);

        var ackText = resolved
            ? (approved ? "Permitido." : "Rechazado.")
            : "Este pedido ya venció o fue resuelto.";
        await botApi.AnswerCallbackQueryAsync(callback.Id, ackText, cancellationToken);

        var resolutionText = resolved
            ? (approved ? "✅ Permitido por vos." : "❌ Rechazado por vos.")
            : "⏱️ Este pedido ya venció (se resolvió solo o expiró).";
        await botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, resolutionText, cancellationToken);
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

                var callback = TelegramUpdateParser.TryParseCallbackQuery(update);
                if(callback != null) {
                    await HandleCallbackQueryAsync(botApi, callback, stoppingToken);
                    continue;
                }

                var message = TelegramUpdateParser.TryParseUpdate(update, options);
                if(message != null) {
                    await _backgroundProcessor.EnqueueAsync(message, stoppingToken);
                }
            }
        }
    }
}
