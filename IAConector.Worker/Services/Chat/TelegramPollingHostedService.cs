using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Services.Approvals;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Services.Chat;

/// <summary>
/// Long polling de Telegram. Los mensajes solo se encolan; los botones se atienden en <see cref="TelegramCallbackDispatcher"/>,
/// fuera del loop, para que uno lento no congele la entrada, y pasan todos por <see cref="TelegramCallbackGuard"/> antes de su handler.
/// </summary>
public sealed class TelegramPollingHostedService : BackgroundService, ITelegramUpdateSink {

    private const int CallbackWorkers = 4;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly ChatWebhookBackgroundProcessor _backgroundProcessor;
    private readonly TelegramUpdateOffsetStore _offsetStore;
    private readonly ITelegramBotApi _botApi;
    private readonly TimeProvider _timeProvider;
    private readonly IApprovalGate _approvalGate;
    private readonly IHerdrDelegationCoordinator _herdrDelegationCoordinator;
    private readonly IHerdrActivityMonitor _herdrActivityMonitor;
    private readonly IHerdrTurnActions _herdrTurnActions;
    private readonly ILogger<TelegramPollingHostedService> _logger;
    private readonly TelegramCallbackDispatcher _callbacks;
    private readonly TelegramCallbackGuard _callbackGuard;

    public TelegramPollingHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        ChatWebhookBackgroundProcessor backgroundProcessor,
        TelegramUpdateOffsetStore offsetStore,
        ITelegramBotApi botApi,
        TimeProvider timeProvider,
        IApprovalGate approvalGate,
        IHerdrDelegationCoordinator herdrDelegationCoordinator,
        IHerdrActivityMonitor herdrActivityMonitor,
        IHerdrTurnActions herdrTurnActions,
        ILogger<TelegramPollingHostedService> logger) {
        _scopeFactory = scopeFactory;
        _options = options;
        _forumOptions = forumOptions;
        _backgroundProcessor = backgroundProcessor;
        _offsetStore = offsetStore;
        _botApi = botApi;
        _timeProvider = timeProvider;
        _approvalGate = approvalGate;
        _herdrDelegationCoordinator = herdrDelegationCoordinator;
        _herdrActivityMonitor = herdrActivityMonitor;
        _herdrTurnActions = herdrTurnActions;
        _logger = logger;
        _callbackGuard = new TelegramCallbackGuard(
            [HerdrDelegationButtons.Prefix, HerdrActivityButtons.Prefix, HerdrTurnButtons.Prefix, ChatCommandButtons.Prefix, AccessButtons.Prefix, TelegramOutboundClient.ApprovalCallbackPrefix],
            forumOptions, IsSenderAllowedAsync, timeProvider, logger);
        _callbacks = new TelegramCallbackDispatcher(botApi, HandleCallbackQueryAsync, timeProvider, logger, CallbackWorkers);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        var callbackWorkers = _callbacks.RunAsync(stoppingToken);
        try {
            await PollAsync(stoppingToken);
        } finally {
            await callbackWorkers;
        }
    }

    private async Task PollAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            var options = _options.CurrentValue;
            if(!options.Enabled || !options.UsePolling || string.IsNullOrWhiteSpace(options.BotToken)) {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            try {
                LogForumMode();
                var poller = new TelegramUpdatePoller(_botApi, _offsetStore, this, _options, _forumOptions, _timeProvider, _logger);
                await poller.RunAsync(stoppingToken);
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Telegram polling loop crashed; retrying in 5s.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    Task ITelegramUpdateSink.OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        return _backgroundProcessor.EnqueueAsync(message, cancellationToken);
    }

    Task ITelegramUpdateSink.OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        return _callbacks.DispatchAsync(callback, cancellationToken);
    }

    /// <summary>
    /// Un botón apretado. No pasa por el pipeline normal de mensajes. Uno de aprobación solo resuelve el
    /// <see cref="IApprovalGate"/> que está bloqueado esperando esta decisión, apaga el "cargando…"
    /// del botón, y edita el mensaje para que no quede ahí invitando a apretarlo de nuevo.
    /// </summary>
    private async Task HandleCallbackQueryAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        var verdict = await _callbackGuard.AuthorizeAsync(callback, cancellationToken);
        if(!verdict.Allowed) {
            await answer.AnswerAsync(verdict.Ack, cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(HerdrDelegationButtons.Prefix, StringComparison.Ordinal)) {
            await HandleHerdrButtonAsync(callback, answer, cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(HerdrActivityButtons.Prefix, StringComparison.Ordinal)) {
            await HandleHerdrActivityButtonAsync(callback, answer, cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(HerdrTurnButtons.Prefix, StringComparison.Ordinal)) {
            var press = new HerdrTurnPress(callback.Data, ChatChannel.Telegram, callback.FromId, callback.Address.ToString(), callback.MessageId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await answer.AnswerAsync(await _herdrTurnActions.HandleButtonAsync(press, cancellationToken), cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(ChatCommandButtons.Prefix, StringComparison.Ordinal)) {
            await HandleCommandButtonAsync(callback, answer, cancellationToken);
            return;
        }

        if(callback.Data.StartsWith(AccessButtons.Prefix, StringComparison.Ordinal)) {
            await HandleAccessButtonAsync(callback, answer, cancellationToken);
            return;
        }

        if(!callback.Data.StartsWith(TelegramOutboundClient.ApprovalCallbackPrefix, StringComparison.Ordinal)) {
            await answer.AnswerAsync(null, cancellationToken);
            return;
        }

        var parts = callback.Data[TelegramOutboundClient.ApprovalCallbackPrefix.Length..].Split(':', 2);
        if(parts.Length != 2 || !Guid.TryParse(parts[1], out var approvalId)) {
            _logger.LogWarning("callback_data de aprobación mal formado: {Data}", callback.Data);
            await answer.AnswerAsync("Botón inválido.", cancellationToken);
            return;
        }

        var approved = parts[0] == "approve";
        var resolved = _approvalGate.TryResolve(approvalId, approved, callback.FromId);

        var ackText = resolved
            ? (approved ? "Permitido." : "Rechazado.")
            : "Este pedido ya venció, ya se resolvió o no es tuyo.";
        await answer.AnswerAsync(ackText, cancellationToken);

        var resolutionText = resolved
            ? (approved ? "✅ Lo permitiste." : "❌ Lo rechazaste.")
            : null;
        if(resolutionText != null) {
            await _botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, resolutionText, cancellationToken);
        }
    }

    private async Task HandleHerdrButtonAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        HerdrButtonOutcome outcome;
        try {
            var pressedIn = new ChatRecipient(ChatChannel.Telegram, callback.Address.ToString());
            outcome = await _herdrDelegationCoordinator.HandleButtonAsync(callback.Data, callback.FromId, pressedIn, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo aplicar el botón de herdr {Data}.", callback.Data);
            outcome = new HerdrButtonOutcome("No pude enviarlo a la sesión.", $"⚠️ No pude enviarlo a la sesión: {ex.Message}");
        }

        await answer.AnswerAsync(outcome.Ack, cancellationToken);
        if(outcome is { ReplacementText: { } text, ReplacementButtons: { } buttons }) {
            await _botApi.EditMessageTextWithButtonsAsync(callback.ChatId, callback.MessageId, text, buttons.Select(b => (b.Text, b.CallbackData)).ToList(), cancellationToken);
        } else if(outcome.ReplacementText != null) {
            await _botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, outcome.ReplacementText, cancellationToken);
        }
    }

    private async Task HandleHerdrActivityButtonAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        HerdrActivityButtonOutcome outcome;
        try {
            outcome = await _herdrActivityMonitor.HandleButtonAsync(callback.Data, ChatChannel.Telegram, callback.FromId, callback.Address.ToString(), cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo leer la sesión de herdr del botón {Data}.", callback.Data);
            outcome = new HerdrActivityButtonOutcome("No pude leer la sesión.", $"⚠️ No pude leer la sesión: {ex.Message}");
        }

        await answer.AnswerAsync(outcome.Ack, cancellationToken);
        if(outcome.Reply != null) {
            var reply = TelegramBoxTables.ToMarkdown(outcome.Reply, out var hadTables);
            if(hadTables) {
                await _botApi.SendFormattedTextAsync(callback.ChatId, callback.ThreadId, TelegramMarkdown.ToHtml(reply), reply, null, cancellationToken);
            } else {
                await _botApi.SendTextAsync(callback.ChatId, callback.ThreadId, reply, null, cancellationToken: cancellationToken);
            }
        }
    }

    /// <summary>Botones de comandos (/limpiar, /skills): en un scope propio, con quien apretó autorizado como el usuario actual.</summary>
    private async Task HandleCommandButtonAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var presser = _callbackGuard.ToAccessProbe(callback);
        var access = await scope.ServiceProvider.GetRequiredService<IChatAccessAppService>().AuthorizeAsync(presser, cancellationToken);
        if(!access.Allowed) {
            await answer.AnswerAsync(TelegramCallbackGuard.NotAllowedAck, cancellationToken);
            return;
        }

        var outcome = await scope.ServiceProvider.GetRequiredService<IChatCommandManager>().HandleButtonAsync(presser, callback.Data, cancellationToken);
        await answer.AnswerAsync(outcome.Ack, cancellationToken);
        if(outcome.ReplacementText != null) {
            await _botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, outcome.ReplacementText, cancellationToken);
        }
    }

    /// <summary>Botones de /acceso y del aviso de solicitud: el manager exige que quien aprieta sea el owner al que se le mostraron.</summary>
    private async Task HandleAccessButtonAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var presser = _callbackGuard.ToAccessProbe(callback);
        var access = await scope.ServiceProvider.GetRequiredService<IChatAccessAppService>().AuthorizeAsync(presser, cancellationToken);
        if(!access.Allowed) {
            await answer.AnswerAsync(TelegramCallbackGuard.NotAllowedAck, cancellationToken);
            return;
        }

        var outcome = await scope.ServiceProvider.GetRequiredService<IAccessAdminManager>().HandleButtonAsync(presser, callback.Data, cancellationToken);
        await answer.AnswerAsync(outcome.Ack, cancellationToken);
        if(outcome.ReplacementText != null) {
            await _botApi.EditMessageTextAsync(callback.ChatId, callback.MessageId, outcome.ReplacementText, cancellationToken);
        }
    }

    private async Task<bool> IsSenderAllowedAsync(InboundChatMessage probe, CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<IChatAccessAppService>();
        var decision = await access.AuthorizeAsync(probe, cancellationToken);
        return decision.Allowed;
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
}
