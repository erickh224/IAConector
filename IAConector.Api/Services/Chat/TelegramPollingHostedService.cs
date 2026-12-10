using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Services.Approvals;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Chat;

public sealed class TelegramPollingHostedService : BackgroundService {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly ChatWebhookBackgroundProcessor _backgroundProcessor;
    private readonly IApprovalGate _approvalGate;
    private readonly IHerdrDelegationCoordinator _herdrDelegationCoordinator;
    private readonly IHerdrActivityMonitor _herdrActivityMonitor;
    private readonly ILogger<TelegramPollingHostedService> _logger;

    public TelegramPollingHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        ChatWebhookBackgroundProcessor backgroundProcessor,
        IApprovalGate approvalGate,
        IHerdrDelegationCoordinator herdrDelegationCoordinator,
        IHerdrActivityMonitor herdrActivityMonitor,
        ILogger<TelegramPollingHostedService> logger) {
        _scopeFactory = scopeFactory;
        _options = options;
        _forumOptions = forumOptions;
        _backgroundProcessor = backgroundProcessor;
        _approvalGate = approvalGate;
        _herdrDelegationCoordinator = herdrDelegationCoordinator;
        _herdrActivityMonitor = herdrActivityMonitor;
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
    private async Task HandleCallbackQueryAsync(ITelegramBotApi botApi, TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        if(callback.Data.StartsWith(HerdrDelegationButtons.Prefix, StringComparison.Ordinal)) {
            await HandleHerdrButtonAsync(botApi, callback, cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(HerdrActivityButtons.Prefix, StringComparison.Ordinal)) {
            await HandleHerdrActivityButtonAsync(botApi, callback, cancellationToken);
            return;
        }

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
        var resolved = _approvalGate.TryResolve(approvalId, approved, callback.FromId);

        var ackText = resolved
            ? (approved ? "Permitido." : "Rechazado.")
            : "Este pedido ya venció, ya se resolvió o no es tuyo.";
        await botApi.AnswerCallbackQueryAsync(callback.Id, ackText, cancellationToken);

        var resolutionText = resolved
            ? (approved ? "✅ Lo permitiste." : "❌ Lo rechazaste.")
            : null;
        if(resolutionText != null) {
            await botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, resolutionText, cancellationToken);
        }
    }

    private async Task HandleHerdrButtonAsync(ITelegramBotApi botApi, TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        HerdrButtonOutcome outcome;
        try {
            outcome = await _herdrDelegationCoordinator.HandleButtonAsync(callback.Data, callback.FromId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo aplicar el botón de herdr {Data}.", callback.Data);
            outcome = new HerdrButtonOutcome("No pude enviarlo a la sesión.", $"⚠️ No pude enviarlo a la sesión: {ex.Message}");
        }

        await botApi.AnswerCallbackQueryAsync(callback.Id, outcome.Ack, cancellationToken);
        if(outcome.ReplacementText != null) {
            await botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, outcome.ReplacementText, cancellationToken);
        }
    }

    private async Task HandleHerdrActivityButtonAsync(ITelegramBotApi botApi, TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        HerdrActivityButtonOutcome outcome;
        try {
            outcome = await _herdrActivityMonitor.HandleButtonAsync(callback.Data, ChatChannel.Telegram, callback.FromId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo leer la sesión de herdr del botón {Data}.", callback.Data);
            outcome = new HerdrActivityButtonOutcome("No pude leer la sesión.", $"⚠️ No pude leer la sesión: {ex.Message}");
        }

        await botApi.AnswerCallbackQueryAsync(callback.Id, outcome.Ack, cancellationToken);
        if(outcome.Reply != null) {
            var reply = TelegramBoxTables.ToMarkdown(outcome.Reply, out var hadTables);
            if(hadTables) {
                await botApi.SendFormattedTextAsync(callback.ChatId, callback.ThreadId, TelegramMarkdown.ToHtml(reply), reply, null, cancellationToken);
            } else {
                await botApi.SendTextAsync(callback.ChatId, callback.ThreadId, reply, null, cancellationToken: cancellationToken);
            }
        }
    }

    private void LogForumMode() {
        var forum = _forumOptions.CurrentValue;
        foreach(var problem in forum.Validate()) {
            _logger.LogWarning("{Problem}", problem);
        }

        if(forum.IsForumEnabled) {
            _logger.LogInformation("Telegram en modo Forum: grupo de temas {ChatId}; el chat privado sigue activo.", forum.ForumChatId);
        }
    }

    private async Task RunPollingLoopAsync(CancellationToken stoppingToken) {
        using var scope = _scopeFactory.CreateScope();
        var botApi = scope.ServiceProvider.GetRequiredService<ITelegramBotApi>();
        var options = _options.CurrentValue;

        await botApi.DeleteWebhookAsync(stoppingToken);
        _logger.LogInformation("Telegram polling started.");
        LogForumMode();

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

                var message = TelegramUpdateParser.TryParseUpdate(update, options, _forumOptions.CurrentValue);
                if(message != null) {
                    await _backgroundProcessor.EnqueueAsync(message, stoppingToken);
                }
            }
        }
    }
}
