using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Domain.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Sigue las instrucciones enviadas a las sesiones de herdr hasta avisar el resultado. La lista se toca solo bajo
/// <c>_sync</c>, sin esperar nada; lo que habla con herdr o con el chat va fuera de ese candado, en el carril de su
/// sesión: un botón no espera a un ciclo que está leyendo otra sesión ni a uno trabado listando herdr. Cada cambio
/// se guarda en la base (<see cref="HerdrDelegationJournal"/>) fuera de los carriles y con tiempo acotado, para
/// retomar todo tras un reinicio sin que una base lenta frene el chat ni el seguimiento.
/// </summary>
internal sealed partial class HerdrDelegationCoordinator : IHerdrDelegationCoordinator {

    private const string ButtonPrefix = HerdrDelegationButtons.Prefix;

    private const string EscapeChoice = "esc";
    private const string EnterChoice = "enter";
    private const int MaxInstructionChars = 16000;
    private const int PermissionScreenLines = 40;
    private const int PromptMatchChars = 40;
    private const int ResumeGraceSeconds = 5;
    private const int MaxListedActions = 6;
    private const int MaxButtonLabelChars = 48;
    private const int InstructionPreviewChars = 160;
    private const int MaxModeCycleSteps = 6;
    private const int ModeFooterReadLines = 12;
    private const string CycleModeKey = "shift+tab";
    private const int MaxDeliveryAttempts = 8;
    private const int MaxEmptyAnswerReads = 3;
    private const int MaxEndedRemembered = 500;

    /// <summary>Unos 12 mensajes de Telegram (el cliente parte en trozos de 3800): más largo se corta y se remite a /leer.</summary>
    private const int MaxReplyChars = 44_000;
    private const string TruncatedReplyNote = "(respuesta truncada: usa /leer)";

    /// <summary>Con el agente quieto, cuánto se espera a que cierre una herramienta que el transcript muestra abierta.</summary>
    private static readonly TimeSpan MaxOpenTurnWait = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan InteractiveStoreBudget = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BackgroundStoreBudget = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LoadRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DeliveryRetryBase = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxDeliveryRetryDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PresentRetryBase = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MaxPresentRetryDelay = TimeSpan.FromMinutes(1);

    private static readonly HerdrButtonOutcome NotWaitingOutcome = new("El agente ya no está esperando esa respuesta.", "⏱️ El agente ya no está esperando esa respuesta.");
    private static readonly HerdrButtonOutcome EndedOutcome = new("Esta solicitud ya terminó.", "⏱️ Esta solicitud ya terminó o venció.");
    private static readonly HerdrButtonOutcome NotYoursOutcome = new("Solo quien pidió la tarea puede responder.", null);
    private static readonly HerdrButtonOutcome NotAllowedOutcome = new("Solo quien puede escribirle a la sesión puede responder.", null);
    private const string WatchLabel = "(permiso pedido en la terminal)";
    private static readonly HerdrButtonOutcome ReshownOutcome = new("Te mandé la pregunta actual.", "⏱️ Ese botón ya no servía, pero la sesión sigue esperando: te mandé la pregunta actual con botones nuevos.");
    private static readonly HerdrButtonOutcome NotReshownOutcome = new("No pude mandarte la pregunta actual.", "⚠️ La sesión sigue esperando y no pude mandarte la pregunta actual: la reintento en unos segundos.");
    private static readonly HerdrButtonOutcome ResumingOutcome = new("Estoy retomando las delegaciones: intenta en unos segundos.", null);
    private static readonly HerdrButtonOutcome HerdrUnavailableOutcome = new("herdr no respondió: intenta de nuevo en unos segundos.", null);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrClient _herdrClient;
    private readonly HerdrCreatedSessionRegistry _createdSessions;
    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly HerdrTranscriptMarks _marks;
    private readonly TopicScreenSettings _screenSettings;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatButtonPrompt> _buttonPrompts;
    private readonly IEnumerable<IChatReactions> _reactions;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrDelegationCoordinator> _logger;
    private readonly object _sync = new();
    private readonly List<HerdrDelegation> _delegations = [];
    private readonly HashSet<string> _forgottenBeforeLoad = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _lanes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, EndedHerdrDelegation> _ended = new(StringComparer.Ordinal);
    private readonly HerdrDelegationJournal _journal;
    private readonly HerdrReplyFilesQueue _replyFiles;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private volatile bool _loaded;
    private bool _storedClaimsSettled;
    private DateTimeOffset _nextLoadAttemptAt = DateTimeOffset.MinValue;
    private bool _herdrDown;

    public HerdrDelegationCoordinator(
        IServiceScopeFactory scopeFactory,
        IHerdrClient herdrClient,
        HerdrCreatedSessionRegistry createdSessions,
        ClaudeTranscriptLocator transcripts,
        HerdrTranscriptMarks marks,
        TopicScreenSettings screenSettings,
        HerdrReplyFilesQueue replyFiles,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatButtonPrompt> buttonPrompts,
        IEnumerable<IChatReactions> reactions,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrDelegationCoordinator> logger) {
        _scopeFactory = scopeFactory;
        _herdrClient = herdrClient;
        _createdSessions = createdSessions;
        _transcripts = transcripts;
        _marks = marks;
        _screenSettings = screenSettings;
        _replyFiles = replyFiles;
        _outboundClients = outboundClients;
        _buttonPrompts = buttonPrompts;
        _reactions = reactions;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _journal = new HerdrDelegationJournal(scopeFactory, timeProvider, logger);
    }

    private HerdrSessionsOptions Options => _options.CurrentValue;

    public async Task<string> DescribeDelegationAsync(string session, string instruction, CancellationToken cancellationToken = default) {
        var target = await RequireWritableSessionAsync(session, cancellationToken);
        var text = NormalizeInstruction(instruction);
        var busy = !IsReady(target.Agent.Status) || HasPendingFor(target.Key);
        var queueNote = busy ? "\n\nLa sesión está ocupada: quedará en cola y la envío apenas se libere." : string.Empty;
        return $"Enviar a la sesión #{target.Number} · {target.DisplayName} ({target.Agent.PaneId})\n\nInstrucción:\n{text}{queueNote}\n\nSi quieres cambiar algo, rechaza y dime qué ajustar.";
    }

    public Task<HerdrDelegationTicket> DelegateAsync(string session, string instruction, HerdrRequester requester, CancellationToken cancellationToken = default) {
        return EnqueueAsync(session, instruction, requester, direct: false, cancellationToken);
    }

    public Task<HerdrDelegationTicket> DelegateDirectAsync(string session, string text, HerdrRequester requester, CancellationToken cancellationToken = default) {
        return EnqueueAsync(session, text, requester, direct: true, cancellationToken);
    }

    /// <summary>
    /// Mientras las delegaciones guardadas no se cargan, la instrucción va a la cola aunque la sesión esté libre: puede
    /// haber una anterior de esa sesión aún sin cargar, y ambas terminarían avisando el mismo turno.
    /// </summary>
    private async Task<HerdrDelegationTicket> EnqueueAsync(string session, string instruction, HerdrRequester requester, bool direct, CancellationToken cancellationToken) {
        var text = NormalizeInstruction(instruction);
        await EnsureLoadedAsync(InteractiveStoreBudget, cancellationToken);
        var target = await RequireWritableSessionAsync(session, cancellationToken);
        HerdrDelegationTicket ticket;
        using(await EnterLaneAsync(target.Key, cancellationToken)) {
            if(FindRepeatedRequest(text, requester, direct, target) is { } repeated) {
                return repeated;
            }

            var delegation = new HerdrDelegation {
                Id = NewId(),
                PaneId = target.Agent.PaneId,
                TerminalId = target.Agent.TerminalId,
                SessionName = target.DisplayName,
                Number = target.Number,
                Instruction = text,
                Requester = requester,
                CreatedAt = _timeProvider.GetUtcNow(),
                Direct = direct
            };

            int pendingBefore;
            lock(_sync) {
                pendingBefore = _delegations.Count(d => d.Key == delegation.Key && d.State != HerdrDelegationState.Finished);
                _delegations.Add(delegation);
            }

            var watch = default(HerdrDelegation);
            if(_loaded && pendingBefore == 0 && IsReady(target.Agent.Status)) {
                try {
                    await SendPromptAsync(delegation, target, cancellationToken);
                } catch(InvalidOperationException) {
                    Remove(delegation);
                    _journal.Stage([delegation], IsTracked);
                    throw;
                }

                ticket = new HerdrDelegationTicket(delegation.Id, target, false, 0);
            } else {
                ticket = new HerdrDelegationTicket(delegation.Id, target, true, pendingBefore + 1);
                if(direct && _loaded && IsBlocked(target.Agent.Status)) {
                    watch = await ReshowBlockedAsync(target, requester, cancellationToken);
                }
            }

            _journal.Stage(watch == null ? [delegation] : [delegation, watch], IsTracked);
        }

        await SaveFromChatAsync(cancellationToken);
        return ticket;
    }

    /// <summary>
    /// El mismo mensaje del chat que vuelve a llegar a la misma sesión (el trabajo que lo atendía se reintentó después de
    /// escribirlo) no se le escribe de nuevo al agente: se responde con la delegación que ya lo lleva, siga o haya
    /// terminado. Un mismo mensaje puede delegar la misma instrucción a varias sesiones, y cada una la recibe.
    /// </summary>
    private HerdrDelegationTicket? FindRepeatedRequest(string text, HerdrRequester requester, bool direct, HerdrSession target) {
        if(requester.MessageId == null) {
            return null;
        }

        HerdrDelegationTicket? ticket = null;
        lock(_sync) {
            var same = _delegations.FirstOrDefault(d => !d.IsWatch && d.Key == target.Key && IsSameRequest(d.Requester, d.Instruction, d.Direct, requester, text, direct));
            if(same != null) {
                var queued = same.State == HerdrDelegationState.Queued;
                var position = queued ? _delegations.Where(d => d.Key == same.Key && d.State != HerdrDelegationState.Finished).TakeWhile(d => d != same).Count() + 1 : 0;
                ticket = new HerdrDelegationTicket(same.Id, target, queued, position);
            }
        }

        if(ticket == null && _ended.Values.FirstOrDefault(e => KeyOf(e.TerminalId, e.PaneId) == target.Key && IsSameRequest(e.Requester, e.Instruction, e.Direct, requester, text, direct)) is { } ended) {
            ticket = new HerdrDelegationTicket(ended.Id, target, false, 0);
        }

        if(ticket != null) {
            _logger.LogInformation("El mensaje {MessageId} ya lo lleva la delegación {Id}: no se le vuelve a escribir a {Session}.", requester.MessageId, ticket.Id, target.DisplayName);
        }

        return ticket;
    }

    private static string KeyOf(string terminalId, string paneId) {
        return terminalId.Length > 0 ? terminalId : paneId;
    }

    private static bool IsSameRequest(HerdrRequester existing, string existingText, bool existingDirect, HerdrRequester requester, string text, bool direct) {
        return existing.MessageId != null
            && existing.Channel == requester.Channel
            && existingDirect == direct
            && string.Equals(existing.MessageId, requester.MessageId, StringComparison.Ordinal)
            && string.Equals(existing.ConversationId, requester.ConversationId, StringComparison.Ordinal)
            && string.Equals(existingText, text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Texto escrito en el tema de una sesión que espera un permiso: queda en cola y se vuelve a mostrar el diálogo con
    /// botones nuevos en esa conversación. Si la delegación activa es de otra conversación, el diálogo también llega al
    /// tema, con los botones de esa delegación: los responde quien la pidió.
    /// </summary>
    private async Task<HerdrDelegation?> ReshowBlockedAsync(HerdrSession session, HerdrRequester requester, CancellationToken cancellationToken) {
        var active = PendingFor(session.Key).FirstOrDefault(d => d.State != HerdrDelegationState.Queued);
        if(active == null) {
            var watch = Watch(session, requester with { UserId = string.Empty });
            await NotifyPermissionAsync(watch, session, cancellationToken);
            return watch;
        }

        if(ResumedRecently(active, _timeProvider.GetUtcNow())) {
            return null;
        }

        if(SameConversation(active.Requester, requester)) {
            await NotifyPermissionAsync(active, session, cancellationToken);
        } else {
            await ShareDialogAsync(active, session, requester, cancellationToken);
        }

        return active;
    }

    /// <summary>
    /// Copia en <paramref name="to"/> el diálogo que la delegación ya mostró a quien la pidió, con los mismos botones.
    /// Si aún no lo mostró o la pregunta cambió, lo presenta de nuevo a quien la pidió y también a <paramref name="to"/>.
    /// </summary>
    private async Task ShareDialogAsync(HerdrDelegation active, HerdrSession session, HerdrRequester to, CancellationToken cancellationToken) {
        string screen;
        try {
            screen = await ReadPermissionScreenAsync(session.Agent.PaneId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude leer la pantalla de {PaneId} para mostrar su permiso en el tema: {Error}", session.Agent.PaneId, ex.Message);
            return;
        }

        if(active.State != HerdrDelegationState.Blocked || !string.Equals(AgentTurnReader.PermissionSignature(screen), active.PermissionSignature, StringComparison.Ordinal)) {
            await PresentPermissionAsync(active, session, screen, cancellationToken, alsoTo: to);
        } else {
            var (text, _) = BuildDialog(session, screen);
            await NotifyWithButtonsAsync(active, to, text, Buttons(active, active.PermissionChoices), cancellationToken);
        }

        active.SharedVersion = active.PromptVersion;
    }

    /// <summary>
    /// Sin delegación enviada, la sesión queda vigilada y su diálogo llega al tema. Con una, el diálogo lo muestra ella;
    /// si es una pregunta de AskUserQuestion pedida desde otra conversación, también se copia al tema, una vez por pregunta.
    /// </summary>
    public async Task<bool> PresentBlockedAsync(HerdrSession session, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default) {
        await EnsureLoadedAsync(BackgroundStoreBudget, cancellationToken);
        if(!_loaded || !session.Writable || !IsBlocked(session.Agent.Status)) {
            return false;
        }

        bool shown;
        var topic = new HerdrRequester(channel, conversationId, string.Empty);
        using(await EnterLaneAsync(session.Key, cancellationToken)) {
            if(PendingFor(session.Key).FirstOrDefault(d => d.State != HerdrDelegationState.Queued) is { } active) {
                shown = await ShareQuestionWithTopicAsync(active, session, topic, cancellationToken);
                _journal.Stage([active], IsTracked);
            } else {
                var watch = Watch(session, topic);
                shown = await NotifyPermissionAsync(watch, session, cancellationToken);
                _journal.Stage([watch], IsTracked);
            }
        }

        await _journal.FlushAsync(BackgroundStoreBudget, cancellationToken);
        return shown;
    }

    private async Task<bool> ShareQuestionWithTopicAsync(HerdrDelegation active, HerdrSession session, HerdrRequester topic, CancellationToken cancellationToken) {
        if(active.State != HerdrDelegationState.Blocked || !active.PermissionSignature.StartsWith(AgentAskDialog.SignaturePrefix, StringComparison.Ordinal)
            || active.SharedVersion == active.PromptVersion || SameConversation(active.Requester, topic) || ResumedRecently(active, _timeProvider.GetUtcNow())) {
            return false;
        }

        await ShareDialogAsync(active, session, topic, cancellationToken);
        return true;
    }

    private static bool SameConversation(HerdrRequester a, HerdrRequester b) {
        return a.Channel == b.Channel && string.Equals(a.ConversationId, b.ConversationId, StringComparison.Ordinal);
    }

    private HerdrDelegation Watch(HerdrSession session, HerdrRequester requester) {
        var now = _timeProvider.GetUtcNow();
        var watch = new HerdrDelegation {
            Id = NewId(),
            PaneId = session.Agent.PaneId,
            TerminalId = session.Agent.TerminalId,
            SessionName = session.DisplayName,
            Number = session.Number,
            Instruction = string.Empty,
            Requester = requester,
            CreatedAt = now,
            Direct = true,
            State = HerdrDelegationState.Sent,
            SentAt = now,
            SentSeq = session.Agent.StateSeq,
            SawActivity = true
        };
        lock(_sync) {
            _delegations.Add(watch);
        }

        return watch;
    }

    public async Task PersistPendingAsync(CancellationToken cancellationToken = default) {
        await _journal.FlushAsync(BackgroundStoreBudget, cancellationToken);
        await _marks.FlushAsync(BackgroundStoreBudget, cancellationToken);
    }

    public IReadOnlyList<HerdrDelegationSnapshot> ListActive() {
        var now = _timeProvider.GetUtcNow();
        lock(_sync) {
            return _delegations
                .Select(d => new HerdrDelegationSnapshot(
                    d.Id,
                    d.Number,
                    d.SessionName,
                    d.PaneId,
                    StateLabel(d.State),
                    d.IsWatch ? WatchLabel : d.Instruction,
                    now - d.CreatedAt,
                    d.TerminalId,
                    d.State is HerdrDelegationState.Typing or HerdrDelegationState.Sent or HerdrDelegationState.Blocked,
                    d.IsWatch,
                    d.State == HerdrDelegationState.Queued))
                .ToList();
        }
    }

    public async Task TickAsync(CancellationToken cancellationToken = default) {
        try {
            await AdvanceAllAsync(cancellationToken);
        } finally {
            _replyFiles.StartSending(cancellationToken);
        }
    }

    private async Task AdvanceAllAsync(CancellationToken cancellationToken) {
        await EnsureLoadedAsync(BackgroundStoreBudget, cancellationToken);
        await SettleStoredClaimsAsync(cancellationToken);
        await _journal.PurgeIfDueAsync(BackgroundStoreBudget, cancellationToken);
        await DeliverDueNoticesAsync(cancellationToken);
        await PersistPendingAsync(cancellationToken);

        List<string> keys;
        lock(_sync) {
            keys = _delegations.Where(d => d.State != HerdrDelegationState.Finished).Select(d => d.Key).Distinct().ToList();
        }

        if(keys.Count == 0) {
            return;
        }

        var sessions = await TryListSessionsAsync(cancellationToken);
        if(sessions == null) {
            return;
        }

        foreach(var key in keys) {
            using(await EnterLaneAsync(key, cancellationToken)) {
                var pending = PendingFor(key);
                await AdvanceSessionAsync(pending, sessions, cancellationToken);
                _journal.Stage(pending, IsTracked);
            }
        }

        await PersistPendingAsync(cancellationToken);
    }

    /// <summary>
    /// Hasta dónde reenvió el espejo cada sesión se guarda aparte de las delegaciones. Una vez cargadas ambas cosas, el
    /// reclamo guardado de una delegación que no se retomó (terminó antes de reiniciar) se libera: si no, retendría el
    /// espejo de su sesión hasta vencer.
    /// </summary>
    private async Task SettleStoredClaimsAsync(CancellationToken cancellationToken) {
        await _marks.EnsureLoadedAsync(BackgroundStoreBudget, cancellationToken);
        if(_storedClaimsSettled || !_loaded || !_marks.IsLoaded) {
            return;
        }

        _marks.ReleaseStoredClaims();
        _storedClaimsSettled = true;
    }

    private async Task AdvanceSessionAsync(List<HerdrDelegation> pending, IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken) {
        if(pending.Count == 0) {
            return;
        }

        var session = FindTracked(sessions, pending[0]);
        if(session == null) {
            foreach(var lost in pending) {
                if(lost.IsWatch) {
                    Forget(lost);
                } else {
                    await EndAsync(lost, $"⚠️ La sesión {lost.SessionName} ya no está abierta. Descarté la instrucción: {Preview(lost.Instruction)}", cancellationToken);
                }
            }

            return;
        }

        foreach(var delegation in pending) {
            Track(delegation, session);
        }

        var active = pending.FirstOrDefault(d => d.State != HerdrDelegationState.Queued);
        if(active is { State: HerdrDelegationState.Typing }) {
            await SettleInterruptedPromptAsync(active, session, cancellationToken);
            return;
        }

        if(active != null) {
            await AdvanceAsync(active, session, cancellationToken);
            return;
        }

        if(IsReady(session.Agent.Status)) {
            await SendQueuedAsync(pending[0], session, cancellationToken);
        }
    }

    /// <summary>
    /// Reintenta los avisos finales pendientes fuera del carril de su sesión: un botón de la delegación siguiente no
    /// espera a que Telegram responda. Una delegación terminada ya no la toca nadie más que su entrega.
    /// </summary>
    private async Task DeliverDueNoticesAsync(CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        List<HerdrDelegation> due;
        lock(_sync) {
            due = _delegations.Where(d => d.State == HerdrDelegationState.Finished && (d.NextDeliveryAt == null || d.NextDeliveryAt <= now)).ToList();
        }

        foreach(var delegation in due.Where(IsTracked)) {
            await DeliverAsync(delegation, cancellationToken);
            _journal.Stage([delegation], IsTracked);
        }
    }

    /// <summary>
    /// Cierra la delegación con su aviso final; la olvida solo cuando el aviso salió (o tras agotar los reintentos).
    /// Libera el transcript hasta <paramref name="reportedTo"/> (lo que leyó el aviso) o, si no lo leyó, hasta su largo
    /// actual: el espejo del tema sigue desde ahí y no repite este turno.
    /// </summary>
    private async Task EndAsync(HerdrDelegation delegation, string notice, CancellationToken cancellationToken, long? reportedTo = null) {
        ReleaseTranscript(delegation, reportedTo);
        delegation.State = HerdrDelegationState.Finished;
        delegation.PendingNotice = notice;
        delegation.PermissionChoices.Clear();
        delegation.DeliveryAttempts = 0;
        delegation.DeliveredParts = 0;
        delegation.NextDeliveryAt = null;
        await DeliverAsync(delegation, cancellationToken);
    }

    private async Task DeliverAsync(HerdrDelegation delegation, CancellationToken cancellationToken) {
        if(!delegation.TryBeginDelivery()) {
            return;
        }

        try {
            await TryDeliverAsync(delegation, cancellationToken);
        } finally {
            delegation.EndDelivery();
        }
    }

    private async Task TryDeliverAsync(HerdrDelegation delegation, CancellationToken cancellationToken) {
        if(await NotifyFinalAsync(delegation, cancellationToken)) {
            QueueReplyFiles(delegation);
            Forget(delegation);
            return;
        }

        delegation.DeliveryAttempts++;
        if(delegation.DeliveryAttempts >= MaxDeliveryAttempts) {
            Forget(delegation);
            _logger.LogError("No pude entregar el aviso final de la delegación {Id} ({Session}) tras {Attempts} intentos; lo descarto.", delegation.Id, delegation.SessionName, delegation.DeliveryAttempts);
            return;
        }

        delegation.NextDeliveryAt = _timeProvider.GetUtcNow() + Backoff(DeliveryRetryBase, delegation.DeliveryAttempts, MaxDeliveryRetryDelay);
    }

    private void QueueReplyFiles(HerdrDelegation delegation) {
        if(delegation.ReplyFiles is not { } reply) {
            return;
        }

        delegation.ReplyFiles = null;
        _replyFiles.Enqueue(new QueuedReplyFiles($"la delegación {delegation.Id}", delegation.Requester.Channel, delegation.Requester.ConversationId, reply));
    }

    private static TimeSpan Backoff(TimeSpan first, int attempt, TimeSpan max) {
        var factor = Math.Pow(2, Math.Clamp(attempt - 1, 0, 16));
        return TimeSpan.FromTicks((long)Math.Min(first.Ticks * factor, max.Ticks));
    }

    /// <summary>Las sesiones de herdr, o null si no responde. Avisa una vez cuando deja de responder y otra cuando vuelve.</summary>
    private async Task<IReadOnlyList<HerdrSession>?> TryListSessionsAsync(CancellationToken cancellationToken) {
        try {
            var sessions = await ListSessionsAsync(cancellationToken);
            if(_herdrDown) {
                _herdrDown = false;
                _logger.LogInformation("herdr volvió a responder: retomo el seguimiento de las delegaciones.");
            }

            return sessions;
        } catch(Exception ex) when(ex is InvalidOperationException or JsonException) {
            if(_herdrDown) {
                _logger.LogDebug("herdr sigue sin responder: {Error}", ex.Message);
            } else {
                _herdrDown = true;
                _logger.LogWarning("herdr no responde ({Error}): las delegaciones quedan en pausa hasta que vuelva. No repito este aviso.", ex.Message);
            }

            return null;
        }
    }

    private async Task<IReadOnlyList<HerdrSession>?> TryListSessionsForButtonAsync(CancellationToken cancellationToken) {
        try {
            return await ListSessionsAsync(cancellationToken);
        } catch(Exception ex) when(ex is InvalidOperationException or JsonException) {
            _logger.LogWarning("herdr no respondió al atender un botón de permiso: {Error}", ex.Message);
            return null;
        }
    }

    public async Task<HerdrButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, ChatRecipient? pressedIn = null, CancellationToken cancellationToken = default) {
        if(ParseButton(callbackData) is not { } button) {
            return new HerdrButtonOutcome("Botón inválido.", null);
        }

        await EnsureLoadedAsync(InteractiveStoreBudget, cancellationToken);
        var delegation = Find(button.DelegationId);
        if(delegation == null) {
            return _loaded || _ended.ContainsKey(button.DelegationId)
                ? await ReopenEndedAsync(button, fromUserId, cancellationToken)
                : ResumingOutcome;
        }

        if(!await CanAnswerAsync(delegation.Requester, fromUserId, cancellationToken)) {
            return NotYoursFor(delegation.Requester);
        }

        HerdrButtonOutcome outcome;
        using(await EnterLaneAsync(delegation.Key, cancellationToken)) {
            outcome = await AnswerAsync(delegation, button, new HerdrButtonPress(fromUserId, pressedIn), cancellationToken);
            _journal.Stage([delegation], IsTracked);
        }

        await SaveFromChatAsync(cancellationToken);
        return outcome;
    }

    private async Task<HerdrButtonOutcome> AnswerAsync(HerdrDelegation delegation, DelegationButton button, HerdrButtonPress press, CancellationToken cancellationToken) {
        if(!IsTracked(delegation) || delegation.State is HerdrDelegationState.Finished or HerdrDelegationState.Queued) {
            return EndedOutcome;
        }

        var label = string.Empty;
        if(delegation.State == HerdrDelegationState.Blocked) {
            if(button.Version != delegation.PromptVersion) {
                return new HerdrButtonOutcome("Ese botón venció.", "⏱️ Ese botón venció: usa los de la pregunta más reciente.");
            }

            if(!delegation.PermissionChoices.TryGetValue(button.Key, out var choice)) {
                return NotWaitingOutcome;
            }

            label = choice;
        } else if(ResumedRecently(delegation, _timeProvider.GetUtcNow())) {
            return NotWaitingOutcome;
        }

        if(await TryListSessionsForButtonAsync(cancellationToken) is not { } sessions) {
            return HerdrUnavailableOutcome;
        }

        var session = FindTracked(sessions, delegation);
        if(session is not { Writable: true }) {
            return new HerdrButtonOutcome("Esa sesión ya no se puede escribir.", null);
        }

        Track(delegation, session);
        if(!IsBlocked(session.Agent.Status)) {
            return NotWaitingOutcome;
        }

        if(delegation.State != HerdrDelegationState.Blocked) {
            return await NotifyPermissionAsync(delegation, session, cancellationToken) ? ReshownOutcome : NotReshownOutcome;
        }

        string screen;
        try {
            screen = await ReadPermissionScreenAsync(delegation.PaneId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo releer la pantalla de {PaneId} antes de responder el permiso.", delegation.PaneId);
            return new HerdrButtonOutcome("No pude leer la pantalla: intenta de nuevo.", null);
        }

        if(!string.Equals(AgentTurnReader.PermissionSignature(screen), delegation.PermissionSignature, StringComparison.Ordinal)) {
            return await PresentPermissionAsync(delegation, session, screen, cancellationToken)
                ? new HerdrButtonOutcome("La pregunta cambió: te mandé la nueva.", "⏱️ La pregunta cambió: responde la nueva.")
                : new HerdrButtonOutcome("No pude mandarte la pregunta nueva.", "⚠️ La pregunta cambió y no pude mandarte la nueva: la reintento en unos segundos.");
        }

        if(AgentAskReader.Read(screen) is { } ask) {
            return await AnswerAskAsync(delegation, session, ask, button.Key, label, press, cancellationToken);
        }

        try {
            await _herdrClient.SendKeysAsync(delegation.PaneId, [button.Key], cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude enviar la respuesta del permiso a {PaneId}: {Error}", delegation.PaneId, ex.Message);
            return HerdrUnavailableOutcome;
        }

        Resume(delegation);
        return new HerdrButtonOutcome("Enviado.", $"▶️ Respondí «{label}» en {delegation.SessionName}. Te aviso cuando termine.");
    }

    /// <summary>
    /// Botón de una delegación que ya terminó (o que se olvidó en un reinicio). Si su sesión sigue esperando una
    /// respuesta, se vuelve a seguir y se manda la pregunta actual con botones nuevos, en vez de solo avisar que terminó.
    /// </summary>
    private async Task<HerdrButtonOutcome> ReopenEndedAsync(DelegationButton button, string fromUserId, CancellationToken cancellationToken) {
        if(!_ended.TryGetValue(button.DelegationId, out var ended)) {
            return EndedOutcome;
        }

        if(!await CanAnswerAsync(ended.Requester, fromUserId, cancellationToken)) {
            return NotYoursFor(ended.Requester);
        }

        if(await TryListSessionsForButtonAsync(cancellationToken) is not { } sessions) {
            return HerdrUnavailableOutcome;
        }

        var session = FindTracked(sessions, ended.TerminalId, ended.PaneId);
        if(session is not { Writable: true } || !IsBlocked(session.Agent.Status)) {
            return EndedOutcome;
        }

        bool shown;
        using(await EnterLaneAsync(session.Key, cancellationToken)) {
            var follower = PendingFor(session.Key).FirstOrDefault(d => d.State != HerdrDelegationState.Queued);
            if(follower != null && !await CanAnswerAsync(follower.Requester, fromUserId, cancellationToken)) {
                return EndedOutcome;
            }

            if(follower is { State: HerdrDelegationState.Blocked }) {
                return new HerdrButtonOutcome("Ese botón venció.", "⏱️ Ese botón venció: usa los de la pregunta más reciente.");
            }

            follower ??= Adopt(ended, session);
            shown = await NotifyPermissionAsync(follower, session, cancellationToken);
            _journal.Stage([follower], IsTracked);
        }

        await SaveFromChatAsync(cancellationToken);
        return shown ? ReshownOutcome : NotReshownOutcome;
    }

    private HerdrDelegation Adopt(EndedHerdrDelegation ended, HerdrSession session) {
        var now = _timeProvider.GetUtcNow();
        var transcript = _transcripts.Find(session.Agent.AgentSessionId);
        var delegation = new HerdrDelegation {
            Id = NewId(),
            PaneId = session.Agent.PaneId,
            TerminalId = session.Agent.TerminalId,
            SessionName = session.DisplayName,
            Number = session.Number,
            Instruction = ended.Instruction,
            Requester = ended.Requester,
            CreatedAt = now,
            Direct = ended.Direct,
            State = HerdrDelegationState.Sent,
            SentAt = now,
            SentSeq = session.Agent.StateSeq,
            SawActivity = true,
            TranscriptFile = transcript,
            TranscriptMark = ClaudeTranscript.Size(transcript)
        };
        lock(_sync) {
            _delegations.Add(delegation);
        }

        if(!delegation.IsWatch) {
            _marks.Claim(session.Key, delegation.TranscriptFile, delegation.TranscriptMark);
        }

        return delegation;
    }

    private void ReleaseTranscript(HerdrDelegation delegation, long? reportedTo) {
        if(delegation.IsWatch || delegation.TranscriptFile == null || delegation.State is HerdrDelegationState.Queued or HerdrDelegationState.Finished) {
            return;
        }

        _marks.Release(delegation.Key, delegation.TranscriptFile, reportedTo ?? ClaudeTranscript.Size(delegation.TranscriptFile));
    }

    public async Task<string> DescribeCloseAsync(string session, CancellationToken cancellationToken = default) {
        var (target, tabPanes) = await RequireClosableAsync(session, cancellationToken);
        var label = target.TabLabel.Length > 0 ? target.TabLabel : target.Agent.TabId;
        var panes = tabPanes.Count > 1 ? $" (incluye {tabPanes.Count} paneles)" : string.Empty;
        return $"Cerrar la pestaña «{label}» ({target.Agent.TabId}) de la sesión #{target.Number} · {target.DisplayName}{panes}.\n\nSe cierra la terminal con todo lo que tenga abierto.";
    }

    public async Task<string> CloseSessionAsync(string session, CancellationToken cancellationToken = default) {
        var (target, tabPanes) = await RequireClosableAsync(session, cancellationToken);
        await _herdrClient.CloseTabAsync(target.Agent.TabId, cancellationToken);
        List<HerdrDelegation> dropped;
        lock(_sync) {
            dropped = _delegations.Where(d => tabPanes.Contains(d.Key) && d.State != HerdrDelegationState.Finished).ToList();
        }

        foreach(var delegation in dropped) {
            ReleaseTranscript(delegation, null);
            Forget(delegation);
        }

        _journal.Stage(dropped, IsTracked);
        await SaveFromChatAsync(cancellationToken);

        var label = target.TabLabel.Length > 0 ? target.TabLabel : target.Agent.TabId;
        var droppedNote = dropped.Count > 0 ? $" Descarté {dropped.Count} instrucción(es) pendiente(s) de esa sesión." : string.Empty;
        return $"Cerré la pestaña «{label}» ({target.Agent.TabId}).{droppedNote}";
    }

    public async Task<AgentPermissionMode> GetPermissionModeAsync(string session, CancellationToken cancellationToken = default) {
        var target = await FindSessionAsync(session, cancellationToken)
            ?? throw new InvalidOperationException($"No existe la sesión '{session}' (o está fuera de la carpeta permitida). Revisa el radar.");
        return await ReadPermissionModeAsync(target.Agent.PaneId, cancellationToken);
    }

    public async Task<string> DescribePermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default) {
        RequireSupportedMode(target);
        var (found, current) = await RequireModeChangeAsync(session, cancellationToken);
        var note = target == AgentPermissionMode.Auto
            ? "\n\nEn modo automático Claude Code decide solo qué acciones aprobar, así que de esa sesión ya no te llegarán botones de permiso salvo en casos que él considere riesgosos."
            : "\n\nEn modo manual el agente te pide permiso antes de cada acción sensible y te llegan los botones.";
        return $"Cambiar el modo de permisos de la sesión #{found.Number} · {found.DisplayName}: de {AgentPermissionModeReader.Label(current)} a {AgentPermissionModeReader.Label(target)}.{note}";
    }

    public async Task<string> SetPermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default) {
        RequireSupportedMode(target);
        var (found, initial) = await RequireModeChangeAsync(session, cancellationToken);
        using(await EnterLaneAsync(found.Key, cancellationToken)) {
            var name = $"#{found.Number} · {found.DisplayName}";
            var targetLabel = AgentPermissionModeReader.Label(target);
            if(initial == target) {
                return $"La sesión {name} ya estaba en modo {targetLabel}.";
            }

            var current = initial;
            for(var step = 0; step < MaxModeCycleSteps; step++) {
                await _herdrClient.SendKeysAsync(found.Agent.PaneId, [CycleModeKey], cancellationToken);
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, Options.PermissionModeStepMilliseconds)), cancellationToken);
                current = await ReadPermissionModeAsync(found.Agent.PaneId, cancellationToken);
                if(current == target) {
                    return $"Listo: la sesión {name} quedó en modo {targetLabel}.";
                }

                if(current == initial) {
                    break;
                }
            }

            return $"No pude dejar la sesión {name} en modo {targetLabel}: quedó en {AgentPermissionModeReader.Label(current)}. Puede que esa versión de Claude Code no tenga ese modo.";
        }
    }

    public string DescribeCreate(string label, string? cwd, string? instruction) {
        var (safeLabel, directory) = ValidateCreate(label, cwd);
        var instructionNote = string.IsNullOrWhiteSpace(instruction) ? string.Empty : $"\n\nY cuando el agente esté listo le envío:\n{NormalizeInstruction(instruction)}";
        return $"Crear la pestaña «{safeLabel}» en {HerdrWorkspaceChooser.Describe(Options.CreateSessionsWorkspaceId)}, con un agente Claude en {directory}.{instructionNote}";
    }

    public async Task<HerdrCreatedSession> CreateSessionAsync(string label, string? cwd, string? instruction, HerdrRequester requester, CancellationToken cancellationToken = default) {
        var (safeLabel, directory) = ValidateCreate(label, cwd);
        var text = string.IsNullOrWhiteSpace(instruction) ? null : NormalizeInstruction(instruction);

        var workspace = await HerdrWorkspaceChooser.ChooseAsync(_herdrClient, Options.CreateSessionsWorkspaceId, cancellationToken);
        var paneId = await _herdrClient.CreateTabAsync(workspace, directory, safeLabel, cancellationToken);
        _createdSessions.Add(paneId);
        await _herdrClient.StartAgentAsync(paneId, $"{AgentNameSlug(safeLabel)}-{NewId()[..4]}", cancellationToken);

        string? delegationId = null;
        if(text != null) {
            var delegation = new HerdrDelegation {
                Id = NewId(),
                PaneId = paneId,
                SessionName = safeLabel,
                Instruction = text,
                Requester = requester,
                CreatedAt = _timeProvider.GetUtcNow()
            };
            lock(_sync) {
                _delegations.Add(delegation);
            }

            _journal.Stage([delegation], IsTracked);
            await SaveFromChatAsync(cancellationToken);
            delegationId = delegation.Id;
        }

        return new HerdrCreatedSession(paneId, safeLabel, directory, delegationId);
    }

    private async Task AdvanceAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        var sentAt = delegation.SentAt ?? now;
        if(session.Agent.StateSeq != 0 && session.Agent.StateSeq != delegation.SentSeq) {
            delegation.SawActivity = true;
        }

        if(delegation.IsWatch && (IsReady(session.Agent.Status) || now - sentAt > TimeSpan.FromMinutes(Math.Max(1, Options.DelegationTimeoutMinutes)))) {
            Forget(delegation);
            return;
        }

        if(now - sentAt > TimeSpan.FromMinutes(Math.Max(1, Options.DelegationTimeoutMinutes))) {
            await EndAsync(delegation, $"⌛ Dejé de seguir a {delegation.SessionName} (#{session.Number}): lleva más de {Options.DelegationTimeoutMinutes} min. Revísala con /leer {session.Number}.", cancellationToken);
            return;
        }

        switch(session.Agent.Status.ToLowerInvariant()) {
            case "working":
                delegation.SawActivity = true;
                delegation.IdleSince = null;
                delegation.EmptyAnswerReads = 0;
                delegation.PresentAttempts = 0;
                delegation.NextPresentAt = null;
                if(delegation.State == HerdrDelegationState.Blocked) {
                    delegation.State = HerdrDelegationState.Sent;
                    delegation.PermissionChoices.Clear();
                }

                break;
            case "blocked":
                delegation.SawActivity = true;
                delegation.IdleSince = null;
                var resumedRecently = ResumedRecently(delegation, now);
                var retryDue = delegation.NextPresentAt is not { } nextPresent || now >= nextPresent;
                if(delegation.State != HerdrDelegationState.Blocked && !resumedRecently && retryDue) {
                    await NotifyPermissionAsync(delegation, session, cancellationToken);
                } else if(delegation.State == HerdrDelegationState.Blocked && !resumedRecently && delegation.PresentedSeq != session.Agent.StateSeq) {
                    await RecheckDialogAsync(delegation, session, cancellationToken);
                }

                break;
            case "idle":
            case "done":
                if(delegation.SawActivity || now - sentAt >= TimeSpan.FromSeconds(Math.Max(1, Options.DelegationStartGraceSeconds))) {
                    await FinishWhenSettledAsync(delegation, session, now, now - sentAt, cancellationToken);
                }

                break;
        }
    }

    /// <summary>
    /// El turno termina cuando el agente lleva <see cref="HerdrAgentStatus.SettleTime"/> sin trabajar y el transcript
    /// no tiene una herramienta abierta. Si el transcript aún no trae la respuesta, se relee en los ciclos siguientes
    /// antes de caer a la pantalla. Una sesión nueva no tiene transcript al enviarle la instrucción: se busca de nuevo
    /// al terminar y su último turno es la respuesta.
    /// </summary>
    private async Task FinishWhenSettledAsync(HerdrDelegation delegation, HerdrSession session, DateTimeOffset now, TimeSpan elapsed, CancellationToken cancellationToken) {
        delegation.IdleSince ??= now;
        var idleFor = now - delegation.IdleSince.Value;
        if(idleFor < HerdrAgentStatus.SettleTime) {
            return;
        }

        if(delegation.TranscriptFile == null && _transcripts.Find(session.Agent.AgentSessionId) is { } found) {
            delegation.TranscriptFile = found;
            delegation.TranscriptMark = 0;
            _marks.Claim(session.Key, found, 0);
        }

        var (turn, readTo) = ReadTranscriptTurn(delegation);
        if(turn is { Open: true } && idleFor < MaxOpenTurnWait) {
            return;
        }

        if(delegation.TranscriptFile != null && turn is not { Answer.Length: > 0 } && delegation.EmptyAnswerReads < MaxEmptyAnswerReads) {
            delegation.EmptyAnswerReads++;
            return;
        }

        await EndAsync(delegation, await FinishedNoticeAsync(delegation, session, turn, elapsed, cancellationToken), cancellationToken, turn is { Answer.Length: > 0 } ? readTo : null);
    }

    /// <summary>
    /// El envío se guarda apenas se escribe, sin esperar al final del ciclo: si el bot se reinicia antes, la fila
    /// seguiría en cola y la instrucción se le escribiría dos veces al agente. Un mensaje escrito en el tema, que quedó
    /// con la reacción de en cola, pasa a la de recibido en vez de recibir otro mensaje.
    /// </summary>
    private async Task SendQueuedAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        if(!session.Writable) {
            await EndAsync(delegation, $"⚠️ La sesión {session.DisplayName} ya no se puede escribir. Descarté la instrucción en cola.", cancellationToken);
            return;
        }

        try {
            await SendPromptAsync(delegation, session, cancellationToken);
        } catch(InvalidOperationException ex) {
            await EndAsync(delegation, $"⚠️ No pude enviar la instrucción en cola a {session.DisplayName}: {ex.Message}", cancellationToken);
            return;
        }

        _journal.Stage([delegation], IsTracked);
        await _journal.FlushAsync(InteractiveStoreBudget, cancellationToken);
        await _marks.FlushAsync(InteractiveStoreBudget, cancellationToken);

        if(delegation.Direct && await ReactAsync(delegation.Requester, ChatReactionEmojis.Seen, cancellationToken)) {
            return;
        }

        await NotifyAsync(delegation, $"📤 {session.DisplayName} (#{session.Number}) quedó libre: le envié tu instrucción en cola.\n📝 {Preview(delegation.Instruction)}", cancellationToken);
    }

    private async Task<bool> ReactAsync(HerdrRequester requester, string emoji, CancellationToken cancellationToken) {
        var reactions = _reactions.FirstOrDefault(r => r.Channel == requester.Channel);
        return reactions != null && requester.MessageId != null && await reactions.ReactAsync(requester.ConversationId, requester.MessageId, emoji, cancellationToken);
    }

    /// <summary>
    /// Antes de escribir se guarda la delegación como <see cref="HerdrDelegationState.Typing"/>, con el tamaño del
    /// transcript: si el bot se cae a mitad del envío, al volver se revisa si llegó en vez de escribirla de nuevo. Si la
    /// base no responde a tiempo se escribe igual, como antes.
    /// </summary>
    private async Task SendPromptAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        var hint = delegation.Direct ? null : Options.DelegationReplyHint?.Trim();
        var prompt = string.IsNullOrEmpty(hint) ? delegation.Instruction : $"{delegation.Instruction}\n\n{hint}";
        delegation.TranscriptFile = _transcripts.Find(session.Agent.AgentSessionId);
        delegation.TranscriptMark = ClaudeTranscript.Size(delegation.TranscriptFile);
        delegation.State = HerdrDelegationState.Typing;
        delegation.SentAt = _timeProvider.GetUtcNow();
        _journal.Stage([delegation], IsTracked);
        await _journal.FlushAsync(InteractiveStoreBudget, cancellationToken);
        try {
            await _herdrClient.PromptAsync(session.Agent.PaneId, prompt, cancellationToken);
        } catch(InvalidOperationException) {
            delegation.State = HerdrDelegationState.Queued;
            delegation.SentAt = null;
            throw;
        }

        MarkSent(delegation, session);
    }

    private void MarkSent(HerdrDelegation delegation, HerdrSession session) {
        _marks.Claim(session.Key, delegation.TranscriptFile, delegation.TranscriptMark);
        delegation.State = HerdrDelegationState.Sent;
        delegation.SentAt = _timeProvider.GetUtcNow();
        delegation.SentSeq = session.Agent.StateSeq;
        delegation.SawActivity = false;
    }

    /// <summary>
    /// Una instrucción que quedó escribiéndose no se vuelve a escribir a ciegas. Llegó si el transcript ya tiene ese
    /// turno o si el agente está trabajando o pidiendo un permiso. Con un estado que herdr no reconoce se espera al ciclo
    /// siguiente. Con el agente quieto, si la pantalla la muestra no se sabe si se envió: se descarta y se avisa para
    /// revisarla. Solo si no aparece en ninguna parte se escribe de nuevo.
    /// </summary>
    private async Task SettleInterruptedPromptAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        if(delegation.TranscriptFile == null && _transcripts.Find(session.Agent.AgentSessionId) is { } found) {
            delegation.TranscriptFile = found;
            delegation.TranscriptMark = 0;
        }

        var busy = HerdrAgentStatus.IsBusy(HerdrAgentStatus.Normalize(session.Agent.Status));
        if(busy || TranscriptHasPrompt(delegation)) {
            _logger.LogInformation("La instrucción de la delegación {Id} ya había llegado a {Session}: no se vuelve a escribir.", delegation.Id, session.DisplayName);
            MarkSent(delegation, session);
            delegation.SawActivity = busy;
            return;
        }

        if(!IsReady(session.Agent.Status)) {
            return;
        }

        string screen;
        try {
            screen = await ReadPermissionScreenAsync(session.Agent.PaneId, cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "No pude leer la pantalla de {Session} para ver si llegó la delegación {Id}; lo reviso en el próximo ciclo.", session.DisplayName, delegation.Id);
            return;
        }

        if(ScreenShows(screen, delegation.Instruction)) {
            await EndAsync(delegation, $"⚠️ No sé si tu instrucción llegó a {session.DisplayName} (#{session.Number}): el envío se cortó y la veo en la pantalla. Revísala con /leer {session.Number} antes de repetirla.\n📝 {Preview(delegation.Instruction)}", cancellationToken);
            return;
        }

        _logger.LogInformation("La instrucción de la delegación {Id} no llegó a {Session}: se escribe de nuevo.", delegation.Id, session.DisplayName);
        try {
            await SendPromptAsync(delegation, session, cancellationToken);
        } catch(InvalidOperationException ex) {
            await EndAsync(delegation, $"⚠️ No pude enviar la instrucción a {session.DisplayName}: {ex.Message}", cancellationToken);
            return;
        }

        _journal.Stage([delegation], IsTracked);
        await _journal.FlushAsync(InteractiveStoreBudget, cancellationToken);
        await _marks.FlushAsync(InteractiveStoreBudget, cancellationToken);
    }

    private bool TranscriptHasPrompt(HerdrDelegation delegation) {
        if(delegation.TranscriptFile == null) {
            return false;
        }

        var start = PromptStart(delegation.Instruction);
        try {
            return ClaudeTranscript.ReadTurnsAfter(delegation.TranscriptFile, delegation.TranscriptMark).Turns
                .Any(t => t.Prompt != null && CollapseSpaces(t.Prompt).Contains(start, StringComparison.Ordinal));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning(ex, "No se pudo leer el transcript {File} para ver si llegó la delegación {Id}.", delegation.TranscriptFile, delegation.Id);
            return false;
        }
    }

    /// <summary>La pantalla corta las líneas largas: se busca el comienzo de la instrucción sin contar los saltos ni los espacios.</summary>
    private static bool ScreenShows(string screen, string instruction) {
        var start = PromptStart(instruction).Replace(" ", string.Empty, StringComparison.Ordinal);
        return start.Length > 0 && CollapseSpaces(screen).Replace(" ", string.Empty, StringComparison.Ordinal).Contains(start, StringComparison.Ordinal);
    }

    private static string PromptStart(string instruction) {
        var collapsed = CollapseSpaces(instruction);
        return collapsed.Length > PromptMatchChars ? collapsed[..PromptMatchChars] : collapsed;
    }

    private static string CollapseSpaces(string text) {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// La sesión cambió de estado sin salir de bloqueada desde que se mostró el diálogo: se respondió por fuera de los
    /// botones (/si, /no, /k, la terminal) y pudo llegar otra pregunta. Si la pantalla muestra otra, se manda.
    /// </summary>
    private async Task RecheckDialogAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        string screen;
        try {
            screen = await ReadPermissionScreenAsync(session.Agent.PaneId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogDebug("No pude releer la pantalla de {PaneId} para ver si cambió su diálogo: {Error}", session.Agent.PaneId, ex.Message);
            return;
        }

        if(string.Equals(AgentTurnReader.PermissionSignature(screen), delegation.PermissionSignature, StringComparison.Ordinal)) {
            delegation.PresentedSeq = session.Agent.StateSeq;
            return;
        }

        await PresentPermissionAsync(delegation, session, screen, cancellationToken);
    }

    private async Task<bool> NotifyPermissionAsync(HerdrDelegation delegation, HerdrSession session, CancellationToken cancellationToken) {
        string screen;
        try {
            screen = await ReadPermissionScreenAsync(session.Agent.PaneId, cancellationToken);
        } catch(InvalidOperationException ex) {
            screen = $"(no pude leer la pantalla: {ex.Message})";
        }

        return await PresentPermissionAsync(delegation, session, screen, cancellationToken);
    }

    private Task<string> ReadPermissionScreenAsync(string paneId, CancellationToken cancellationToken) {
        return _herdrClient.ReadAsync(paneId, PermissionScreenLines, HerdrReadSource.Visible, cancellationToken);
    }

    /// <summary>
    /// Manda la pregunta con botones nuevos (los anteriores vencen) a quien pidió la delegación y, si se indica, también
    /// a <paramref name="alsoTo"/>. Si el envío falla, la delegación no queda esperando una respuesta que nadie puede dar:
    /// vuelve a trabajando y un ciclo posterior la reintenta, cada vez más espaciado.
    /// </summary>
    private async Task<bool> PresentPermissionAsync(HerdrDelegation delegation, HerdrSession session, string screen, CancellationToken cancellationToken, HerdrRequester? alsoTo = null) {
        var (text, choices) = BuildDialog(session, screen);
        delegation.PromptVersion++;
        var buttons = Buttons(delegation, choices);

        if(!await NotifyWithButtonsAsync(delegation, delegation.Requester, text, buttons, cancellationToken)) {
            delegation.State = HerdrDelegationState.Sent;
            delegation.PermissionChoices.Clear();
            delegation.PresentAttempts++;
            delegation.NextPresentAt = _timeProvider.GetUtcNow() + Backoff(PresentRetryBase, delegation.PresentAttempts, MaxPresentRetryDelay);
            _logger.LogWarning("No pude mandar la pregunta de permiso de la delegación {Id} ({Session}); la reintento en {Delay}.", delegation.Id, delegation.SessionName, delegation.NextPresentAt - _timeProvider.GetUtcNow());
            return false;
        }

        delegation.State = HerdrDelegationState.Blocked;
        delegation.PermissionChoices = choices;
        delegation.PermissionSignature = AgentTurnReader.PermissionSignature(screen);
        delegation.PresentedSeq = session.Agent.StateSeq;
        delegation.PresentAttempts = 0;
        delegation.NextPresentAt = null;
        if(alsoTo != null) {
            await NotifyWithButtonsAsync(delegation, alsoTo, text, buttons, cancellationToken);
        }

        return true;
    }

    private static (string Text, Dictionary<string, string> Choices) BuildDialog(HerdrSession session, string screen) {
        if(AgentAskReader.Read(screen) is { } ask) {
            return BuildAskDialog(session, ask);
        }

        var prompt = AgentTurnReader.ReadPermissionPrompt(screen);
        var choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var text = new StringBuilder($"⏸️ {session.DisplayName} (#{session.Number}) está esperando tu respuesta.\n\n");
        if(prompt != null) {
            text.Append(prompt.Question.Length > 0 ? prompt.Question : "(sin texto de pregunta)");
            foreach(var option in prompt.Options) {
                choices[option.Key] = $"{option.Key}. {option.Label}";
            }
        } else {
            text.Append(AgentTurnReader.PermissionFallbackText(screen));
            choices[EnterChoice] = "Enter (opción marcada)";
        }

        choices[EscapeChoice] = "Esc (cancelar)";
        return (text.ToString(), choices);
    }

    private static List<ChatButton> Buttons(HerdrDelegation delegation, IReadOnlyDictionary<string, string> choices) {
        return choices
            .Select(choice => new ChatButton(Shorten(choice.Value, MaxButtonLabelChars), $"{ButtonPrefix}{delegation.Id}.{delegation.PromptVersion}:{choice.Key}"))
            .ToList();
    }

    private async Task<string> FinishedNoticeAsync(HerdrDelegation delegation, HerdrSession session, ClaudeTranscriptTurn? fromTranscript, TimeSpan elapsed, CancellationToken cancellationToken) {
        if(fromTranscript is { Answer.Length: > 0 }) {
            delegation.ReplyFiles = new HerdrReplyFiles(fromTranscript.Answer, session.Agent.Cwd);
            delegation.TurnButtons = HerdrTurnButtons.For(delegation.Requester.Channel, delegation.TranscriptFile, fromTranscript);
            return FinishedFromTranscript(delegation, session, fromTranscript, elapsed);
        }

        AgentTurn turn;
        try {
            var raw = await _herdrClient.ReadAsync(session.Agent.PaneId, FallbackLines(delegation), HerdrReadSource.History, cancellationToken);
            turn = AgentTurnReader.ReadLastTurn(AgentScreenTrimmer.StripChrome(raw), Math.Max(100, Options.DelegationReplyChars));
        } catch(InvalidOperationException ex) {
            turn = new AgentTurn([], $"(no pude leer la respuesta: {ex.Message})");
        }

        var text = new StringBuilder($"✅ {session.DisplayName} (#{session.Number}) terminó · {FormatElapsed(elapsed)}\n");
        text.Append($"📝 {Preview(delegation.Instruction)}\n");
        if(turn.Actions.Count > 0) {
            var listed = string.Join(", ", turn.Actions.Take(MaxListedActions).Select(a => Shorten(a, 60)));
            var extra = turn.Actions.Count > MaxListedActions ? $" y {turn.Actions.Count - MaxListedActions} más" : string.Empty;
            text.Append($"🔧 {listed}{extra}\n");
        }

        if(turn.Reply != null) {
            delegation.ReplyFiles = new HerdrReplyFiles(turn.Reply, session.Agent.Cwd);
        }

        text.Append('\n').Append(turn.Reply ?? $"(no encontré la respuesta en pantalla; revísala con /leer {session.Number})");
        return text.ToString();
    }

    /// <summary>Lo fijado con /monitor en la conversación que pidió; si no, DelegationReadLines.</summary>
    private int FallbackLines(HerdrDelegation delegation) {
        return _screenSettings.LinesFor(delegation.Requester.ConversationId) ?? Math.Max(1, Options.DelegationReadLines);
    }

    /// <summary>El último turno desde que se envió la instrucción y hasta qué byte se leyó.</summary>
    private (ClaudeTranscriptTurn? Turn, long? ReadTo) ReadTranscriptTurn(HerdrDelegation delegation) {
        if(delegation.TranscriptFile == null) {
            return (null, null);
        }

        try {
            var read = ClaudeTranscript.ReadTurnsAfter(delegation.TranscriptFile, delegation.TranscriptMark);
            return (read.Turns.LastOrDefault(), read.End);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning(ex, "No se pudo leer el transcript {File}; la respuesta se toma de la pantalla.", delegation.TranscriptFile);
            return (null, null);
        }
    }

    /// <summary>
    /// En Telegram la respuesta del transcript va completa (su cliente la parte en mensajes) y solo una enorme se corta.
    /// Los demás canales mandan un solo mensaje con tope de largo, así que ahí se corta en <c>DelegationReplyChars</c>.
    /// </summary>
    private string FinishedFromTranscript(HerdrDelegation delegation, HerdrSession session, ClaudeTranscriptTurn turn, TimeSpan elapsed) {
        var maxChars = delegation.Requester.Channel == ChatChannel.Telegram ? MaxReplyChars : Math.Max(100, Options.DelegationReplyChars);
        var answer = turn.Answer.Length > maxChars ? $"{turn.Answer[..maxChars].TrimEnd()}\n\n{TruncatedReplyNote}" : turn.Answer;
        var footer = ClaudeTranscript.Footer(turn);
        if(delegation.Direct) {
            return footer.Length > 0 ? $"{answer}\n\n{footer}" : answer;
        }

        var text = new StringBuilder($"✅ {session.DisplayName} (#{session.Number}) terminó · {FormatElapsed(elapsed)}\n");
        text.Append($"📝 {Preview(delegation.Instruction)}\n\n").Append(answer);
        if(footer.Length > 0) {
            text.Append("\n\n").Append(footer);
        }

        return text.ToString();
    }

    /// <summary>True si el aviso salió (o si el canal no tiene cliente de salida y no hay nada que reintentar).</summary>
    private Task<bool> NotifyAsync(HerdrDelegation delegation, string text, CancellationToken cancellationToken) {
        return NotifyAsync(delegation, delegation.Requester, text, cancellationToken);
    }

    private async Task<bool> NotifyAsync(HerdrDelegation delegation, HerdrRequester to, string text, CancellationToken cancellationToken) {
        var client = _outboundClients.FirstOrDefault(c => c.Channel == to.Channel);
        if(client == null) {
            _logger.LogWarning("No hay cliente de salida para {Channel}; no se pudo avisar de la delegación {Id}.", to.Channel, delegation.Id);
            return true;
        }

        try {
            await client.SendTextAsync(new OutboundChatMessage {
                Channel = to.Channel,
                ConversationId = to.ConversationId,
                ReplyToMessageId = to.Channel == delegation.Requester.Channel && to.ConversationId == delegation.Requester.ConversationId ? delegation.Requester.MessageId : null,
                Text = text
            }, cancellationToken);
            return true;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No se pudo avisar de la delegación {Id}: {Error}", delegation.Id, ex.Message);
            return false;
        }
    }

    /// <summary>Como <see cref="NotifyAsync"/>, pero si el aviso se cortó a mitad recuerda cuántas partes salieron para no repetirlas.</summary>
    private async Task<bool> NotifyFinalAsync(HerdrDelegation delegation, CancellationToken cancellationToken) {
        var client = _outboundClients.FirstOrDefault(c => c.Channel == delegation.Requester.Channel);
        if(client == null) {
            return await NotifyAsync(delegation, delegation.PendingNotice ?? string.Empty, cancellationToken);
        }

        try {
            await client.SendTextAsync(new OutboundChatMessage {
                Channel = delegation.Requester.Channel,
                ConversationId = delegation.Requester.ConversationId,
                ReplyToMessageId = delegation.Requester.MessageId,
                Text = delegation.PendingNotice ?? string.Empty,
                SkipParts = delegation.DeliveredParts,
                Buttons = delegation.TurnButtons
            }, cancellationToken);
            return true;
        } catch(ChatPartialDeliveryException ex) when(!cancellationToken.IsCancellationRequested) {
            delegation.DeliveredParts = Math.Max(delegation.DeliveredParts, ex.DeliveredParts);
            _logger.LogWarning("El aviso final de la delegación {Id} se cortó tras {Parts} de {Total} partes: reintento solo las que faltan. {Error}", delegation.Id, ex.DeliveredParts, ex.TotalParts, ex.InnerException?.Message);
            return false;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No se pudo avisar de la delegación {Id}: {Error}", delegation.Id, ex.Message);
            return false;
        }
    }

    private async Task<bool> NotifyWithButtonsAsync(HerdrDelegation delegation, HerdrRequester to, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken) {
        var prompt = _buttonPrompts.FirstOrDefault(p => p.Channel == to.Channel);
        if(prompt == null) {
            return await NotifyAsync(delegation, to, text + "\n\nEste canal no tiene botones: responde en la terminal.", cancellationToken);
        }

        try {
            await prompt.SendWithButtonsAsync(to.ConversationId, text, buttons, cancellationToken);
            return true;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No se pudieron mandar los botones de la delegación {Id}: {Error}", delegation.Id, ex.Message);
            return false;
        }
    }


    private async Task<HerdrSession> RequireWritableSessionAsync(string session, CancellationToken cancellationToken) {
        var target = await FindSessionAsync(session, cancellationToken)
            ?? throw new InvalidOperationException($"No existe la sesión '{session}' (o está fuera de la carpeta permitida). Revisa el radar.");
        if(!target.Writable) {
            throw new InvalidOperationException($"La sesión #{target.Number} · {target.DisplayName} es de solo lectura. Solo puedo escribir en: {WritableNamesLabel()}.");
        }

        return target;
    }

    private async Task<(HerdrSession Target, IReadOnlySet<string> TabPanes)> RequireClosableAsync(string session, CancellationToken cancellationToken) {
        var sessions = await ListSessionsAsync(cancellationToken);
        var target = FindIn(sessions, session)
            ?? throw new InvalidOperationException($"No existe la sesión '{session}' (o está fuera de la carpeta permitida). Revisa el radar.");
        var tabSessions = sessions.Where(s => s.Agent.TabId == target.Agent.TabId).ToList();
        if(tabSessions.Any(s => !s.Writable)) {
            throw new InvalidOperationException($"No puedo cerrar la pestaña de la sesión #{target.Number} · {target.DisplayName}: es de solo lectura. Solo puedo cerrar: {WritableNamesLabel()}.");
        }

        return (target, tabSessions.Select(s => s.Key).ToHashSet(StringComparer.Ordinal));
    }

    private async Task<(HerdrSession Session, AgentPermissionMode Current)> RequireModeChangeAsync(string session, CancellationToken cancellationToken) {
        var target = await RequireWritableSessionAsync(session, cancellationToken);
        if(IsBlocked(target.Agent.Status)) {
            throw new InvalidOperationException($"La sesión #{target.Number} · {target.DisplayName} está esperando un permiso. Respóndelo primero y después cambio el modo.");
        }

        return (target, await ReadPermissionModeAsync(target.Agent.PaneId, cancellationToken));
    }

    private async Task<AgentPermissionMode> ReadPermissionModeAsync(string paneId, CancellationToken cancellationToken) {
        var screen = await _herdrClient.ReadAsync(paneId, ModeFooterReadLines, HerdrReadSource.Visible, cancellationToken);
        return AgentPermissionModeReader.Detect(screen);
    }

    private static void RequireSupportedMode(AgentPermissionMode target) {
        if(target is not (AgentPermissionMode.Auto or AgentPermissionMode.Manual)) {
            throw new InvalidOperationException("Solo puedo dejar una sesión en modo automático o manual.");
        }
    }

    /// <summary>Como /nuevo: la carpeta se compara con la raíz ya resueltos los <c>..</c> y los enlaces, así que un enlace dentro de la raíz que apunte afuera se rechaza.</summary>
    private (string Label, string Directory) ValidateCreate(string label, string? cwd) {
        if(!Options.AllowCreateSessions) {
            throw new InvalidOperationException("Crear sesiones está desactivado (Herdr:AllowCreateSessions).");
        }

        var safeLabel = LabelPattern().Replace(label ?? string.Empty, string.Empty).Trim();
        if(safeLabel.Length == 0) {
            throw new InvalidOperationException("La pestaña nueva necesita un nombre con letras o números.");
        }

        safeLabel = safeLabel.Length > 30 ? safeLabel[..30].TrimEnd() : safeLabel;
        if(string.IsNullOrWhiteSpace(Options.AllowedRootPath) || SessionFilePaths.ResolveReal(Options.AllowedRootPath) is not { } root) {
            throw new InvalidOperationException("Falta Herdr:AllowedRootPath o no se puede resolver: sin raíz permitida no abro sesiones.");
        }

        var requested = string.IsNullOrWhiteSpace(cwd) ? root : Path.IsPathRooted(cwd) ? cwd : Path.Combine(root, cwd);
        var directory = SessionFilePaths.ResolveReal(requested) ?? throw new InvalidOperationException($"No pude resolver la carpeta '{requested}'.");
        if(!SessionFilePaths.IsUnder(directory, root)) {
            throw new InvalidOperationException($"La carpeta '{directory}' está fuera de la permitida ({root}).");
        }

        if(!Directory.Exists(directory)) {
            throw new InvalidOperationException($"La carpeta '{directory}' no existe.");
        }

        return (safeLabel, directory);
    }

    private async Task<IReadOnlyList<HerdrSession>> ListSessionsAsync(CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHerdrSessionManager>().ListAsync(cancellationToken);
    }

    private async Task<HerdrSession?> FindSessionAsync(string session, CancellationToken cancellationToken) {
        return FindIn(await ListSessionsAsync(cancellationToken), session);
    }

    private static HerdrSession? FindIn(IReadOnlyList<HerdrSession> sessions, string selector) {
        var trimmed = selector.Trim().TrimStart('#');
        if(int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) {
            return sessions.FirstOrDefault(s => s.Number == number);
        }

        return sessions.FirstOrDefault(s => s.Agent.TerminalId.Length > 0 && string.Equals(s.Agent.TerminalId, trimmed, StringComparison.Ordinal))
            ?? sessions.FirstOrDefault(s => string.Equals(s.Agent.PaneId, trimmed, StringComparison.OrdinalIgnoreCase))
            ?? sessions.SingleOrDefaultIfUnique(s =>
                string.Equals(s.TabLabel, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(s.Agent.Name, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Retoma las delegaciones guardadas antes del reinicio. Si la base no responde en <paramref name="budget"/>,
    /// sigue sin ellas y lo reintenta pasado <see cref="LoadRetryDelay"/>.
    /// </summary>
    private async Task EnsureLoadedAsync(TimeSpan budget, CancellationToken cancellationToken) {
        if(_loaded || _timeProvider.GetUtcNow() < _nextLoadAttemptAt) {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(budget);

        try {
            await _loadGate.WaitAsync(limit.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return;
        }

        try {
            if(_loaded) {
                return;
            }

            var stored = await _journal.LoadAsync(limit.Token);
            if(stored == null) {
                _nextLoadAttemptAt = _timeProvider.GetUtcNow() + LoadRetryDelay;
                return;
            }

            int resumed;
            List<HerdrDelegation> repeated;
            lock(_sync) {
                var older = stored
                    .Where(r => r.EndedAt == null && !_forgottenBeforeLoad.Contains(r.Id) && _delegations.All(d => d.Id != r.Id))
                    .Select(HerdrDelegation.FromStored)
                    .ToList();
                repeated = _delegations
                    .Where(d => d.State == HerdrDelegationState.Queued && !d.IsWatch
                        && stored.Any(r => r.Id != d.Id && KeyOf(r.TerminalId, r.PaneId) == d.Key && IsSameRequest(new HerdrRequester(r.Channel, r.ConversationId, r.UserId, r.ReplyToMessageId), r.Instruction, r.Direct, d.Requester, d.Instruction, d.Direct)))
                    .ToList();
                foreach(var duplicate in repeated) {
                    _delegations.Remove(duplicate);
                }

                _delegations.InsertRange(0, older);
                resumed = older.Count;
                foreach(var delegation in older.Where(d => !d.IsWatch && d.State is HerdrDelegationState.Typing or HerdrDelegationState.Sent or HerdrDelegationState.Blocked)) {
                    _marks.Claim(delegation.Key, delegation.TranscriptFile, delegation.TranscriptMark);
                }

                foreach(var row in stored.Where(r => r.EndedAt != null && !_ended.ContainsKey(r.Id))) {
                    Remember(new EndedHerdrDelegation(row.Id, row.TerminalId, row.PaneId, row.Instruction, row.Direct, new HerdrRequester(row.Channel, row.ConversationId, row.UserId, row.ReplyToMessageId), row.EndedAt!.Value));
                }

                _loaded = true;
                _forgottenBeforeLoad.Clear();
            }

            if(resumed > 0) {
                _logger.LogInformation("Retomé {Count} delegación(es) guardadas antes del reinicio.", resumed);
            }

            if(repeated.Count > 0) {
                _journal.Stage(repeated, IsTracked);
                _logger.LogInformation("Descarté {Count} instrucción(es) en cola que repetían un mensaje ya delegado antes del reinicio.", repeated.Count);
            }
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            _nextLoadAttemptAt = _timeProvider.GetUtcNow() + LoadRetryDelay;
        } finally {
            _loadGate.Release();
        }
    }

    /// <summary>Guarda los cambios hechos desde el chat sin hacerlo esperar a la base: lo que no alcance, lo guarda el próximo ciclo.</summary>
    private async Task SaveFromChatAsync(CancellationToken cancellationToken) {
        await _journal.FlushAsync(InteractiveStoreBudget, cancellationToken);
        await _marks.FlushAsync(InteractiveStoreBudget, cancellationToken);
    }

    private bool HasPendingFor(string key) {
        lock(_sync) {
            return _delegations.Any(d => d.Key == key && d.State != HerdrDelegationState.Finished);
        }
    }

    private List<HerdrDelegation> PendingFor(string key) {
        lock(_sync) {
            return _delegations.Where(d => d.Key == key && d.State != HerdrDelegationState.Finished).ToList();
        }
    }

    private HerdrDelegation? Find(string id) {
        lock(_sync) {
            return _delegations.FirstOrDefault(d => d.Id == id);
        }
    }

    private bool IsTracked(HerdrDelegation delegation) {
        lock(_sync) {
            return _delegations.Contains(delegation);
        }
    }

    /// <summary>Turno exclusivo para hablar con una sesión: ordena el envío de la cola, los botones y el cambio de modo.</summary>
    private async Task<IDisposable> EnterLaneAsync(string key, CancellationToken cancellationToken) {
        var lane = _lanes.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await lane.WaitAsync(cancellationToken);
        return new LaneTurn(lane);
    }

    /// <summary>
    /// La sesión de una delegación: por su terminal. Por pane solo mientras no se conozca la terminal (una sesión
    /// recién creada), porque un pane reciclado es otra sesión y nunca debe recibir la cola de la anterior.
    /// </summary>
    private static HerdrSession? FindTracked(IReadOnlyList<HerdrSession> sessions, HerdrDelegation delegation) {
        return FindTracked(sessions, delegation.TerminalId, delegation.PaneId);
    }

    private static HerdrSession? FindTracked(IReadOnlyList<HerdrSession> sessions, string terminalId, string paneId) {
        return terminalId.Length > 0
            ? sessions.FirstOrDefault(s => string.Equals(s.Agent.TerminalId, terminalId, StringComparison.Ordinal))
            : sessions.FirstOrDefault(s => string.Equals(s.Agent.PaneId, paneId, StringComparison.Ordinal));
    }

    private static void Track(HerdrDelegation delegation, HerdrSession session) {
        delegation.Number = session.Number;
        delegation.PaneId = session.Agent.PaneId;
        if(delegation.TerminalId.Length == 0) {
            delegation.TerminalId = session.Agent.TerminalId;
        }
    }

    private void Remove(HerdrDelegation delegation) {
        lock(_sync) {
            _delegations.Remove(delegation);
        }
    }

    /// <summary>
    /// Deja de seguirla y la recuerda un tiempo, para reconocer sus botones viejos. Si las guardadas aún no se cargaron,
    /// anota que terminó: su fila vieja en la base no debe volver a seguirse al cargarlas.
    /// </summary>
    private void Forget(HerdrDelegation delegation) {
        lock(_sync) {
            _delegations.Remove(delegation);
            if(!_loaded) {
                _forgottenBeforeLoad.Add(delegation.Id);
            }
        }

        Remember(new EndedHerdrDelegation(delegation.Id, delegation.TerminalId, delegation.PaneId, delegation.Instruction, delegation.Direct, delegation.Requester, _timeProvider.GetUtcNow()));
    }

    private void Remember(EndedHerdrDelegation ended) {
        _ended[ended.Id] = ended;
        if(_ended.Count <= MaxEndedRemembered) {
            return;
        }

        var cutoff = _timeProvider.GetUtcNow() - HerdrDelegationJournal.EndedRetention;
        foreach(var stale in _ended.Values.Where(e => e.EndedAt < cutoff).ToList()) {
            _ended.TryRemove(stale.Id, out _);
        }

        foreach(var oldest in _ended.Values.OrderBy(e => e.EndedAt).Take(_ended.Count - MaxEndedRemembered).ToList()) {
            _ended.TryRemove(oldest.Id, out _);
        }
    }

    private static bool ResumedRecently(HerdrDelegation delegation, DateTimeOffset now) {
        return delegation.ResumedAt is { } resumed && now - resumed < TimeSpan.FromSeconds(ResumeGraceSeconds);
    }

    /// <summary>
    /// Una delegación la responde quien la pidió. Un permiso de la terminal (sin quien lo pidiera), quien pueda escribirle
    /// a la sesión desde esa conversación: el mismo control de acceso que un mensaje en el tema, con rol owner.
    /// </summary>
    private async Task<bool> CanAnswerAsync(HerdrRequester requester, string userId, CancellationToken cancellationToken) {
        if(requester.UserId.Length > 0) {
            return string.Equals(requester.UserId, userId, StringComparison.Ordinal);
        }

        using var scope = _scopeFactory.CreateScope();
        var access = scope.ServiceProvider.GetService<IChatAccessAppService>();
        if(access == null) {
            return false;
        }

        var address = ChatAddress.Parse(requester.ConversationId);
        var probe = new InboundChatMessage {
            MessageId = $"button:{Guid.NewGuid():N}",
            Channel = requester.Channel,
            ConversationId = requester.ConversationId,
            ThreadId = address.ThreadId,
            Sender = new ChatUser { Id = userId },
            IsBotMentioned = true,
            IsGroupConversation = !string.Equals(address.ChatId, userId, StringComparison.Ordinal),
            ReceivedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };
        var decision = await access.AuthorizeAsync(probe, cancellationToken);
        return decision.Allowed && ChatRoles.IsAtLeast(decision.Role, ChatRoles.Owner);
    }

    private static HerdrButtonOutcome NotYoursFor(HerdrRequester requester) {
        return requester.UserId.Length > 0 ? NotYoursOutcome : NotAllowedOutcome;
    }

    private string WritableNamesLabel() {
        if(Options.WritableMode == HerdrWritableMode.All) {
            return "sesiones con un agente Claude Code";
        }

        var names = Options.WritableSessionNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        return names.Count == 0 ? "ninguna (configura Herdr:WritableSessionNames)" : string.Join(", ", names);
    }

    private static string NormalizeInstruction(string instruction) {
        var text = (instruction ?? string.Empty).Trim();
        if(text.Length == 0) {
            throw new InvalidOperationException("La instrucción está vacía.");
        }

        if(text.Length > MaxInstructionChars) {
            throw new InvalidOperationException($"La instrucción es demasiado larga ({text.Length} caracteres; máximo {MaxInstructionChars}).");
        }

        return text;
    }

    private static bool IsReady(string status) {
        return status.Equals("idle", StringComparison.OrdinalIgnoreCase) || status.Equals("done", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBlocked(string status) {
        return status.Equals("blocked", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Lee "hd:&lt;id&gt;.&lt;versión&gt;:&lt;tecla&gt;". El formato viejo sin versión se acepta
    /// pero sale con versión nula, así que nunca coincide y responde que venció.
    /// </summary>
    private static DelegationButton? ParseButton(string callbackData) {
        if(!callbackData.StartsWith(ButtonPrefix, StringComparison.Ordinal)) {
            return null;
        }

        var parts = callbackData[ButtonPrefix.Length..].Split(':', 2);
        if(parts.Length != 2) {
            return null;
        }

        var target = parts[0].Split('.', 2);
        int? version = target.Length == 2 && int.TryParse(target[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        return new DelegationButton(target[0], version, parts[1]);
    }

    private static string StateLabel(HerdrDelegationState state) {
        return state switch {
            HerdrDelegationState.Queued => "en cola",
            HerdrDelegationState.Typing => "enviando la instrucción",
            HerdrDelegationState.Sent => "trabajando",
            HerdrDelegationState.Finished => "entregando el aviso final",
            _ => "esperando tu permiso"
        };
    }

    private static string NewId() {
        return Guid.NewGuid().ToString("N")[..8];
    }

    private static string AgentNameSlug(string label) {
        var slug = new string(label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return slug.Length == 0 ? "sesion" : slug;
    }

    private static string Preview(string text) {
        var singleLine = text.ReplaceLineEndings(" ");
        return Shorten(singleLine, InstructionPreviewChars);
    }

    private static string Shorten(string text, int maxChars) {
        return text.Length <= maxChars ? text : text[..(maxChars - 1)].TrimEnd() + "…";
    }

    private static string FormatElapsed(TimeSpan elapsed) {
        if(elapsed.TotalSeconds < 60) {
            return $"{Math.Max(1, (int)elapsed.TotalSeconds)} s";
        }

        return elapsed.TotalMinutes < 60
            ? $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds} s"
            : $"{(int)elapsed.TotalHours} h {elapsed.Minutes} min";
    }

    [GeneratedRegex(@"[^\p{L}\p{N} _\-]")]
    private static partial Regex LabelPattern();

    private readonly record struct DelegationButton(string DelegationId, int? Version, string Key);

    /// <param name="PressedIn">Dónde se apretó; null si no se sabe.</param>
    private readonly record struct HerdrButtonPress(string UserId, ChatRecipient? PressedIn);

    private sealed record EndedHerdrDelegation(string Id, string TerminalId, string PaneId, string Instruction, bool Direct, HerdrRequester Requester, DateTimeOffset EndedAt);

    private sealed class LaneTurn(SemaphoreSlim lane) : IDisposable {
        private int _released;

        public void Dispose() {
            if(Interlocked.Exchange(ref _released, 1) == 0) {
                lane.Release();
            }
        }
    }
}

internal static class HerdrSessionSelectorExtensions {
    public static HerdrSession? SingleOrDefaultIfUnique(this IEnumerable<HerdrSession> sessions, Func<HerdrSession, bool> predicate) {
        var matches = sessions.Where(predicate).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }
}
