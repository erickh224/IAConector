using System.Globalization;
using IAConector.Abstractions.LocalControl;
using IAConector.Abstractions.Pairing;
using IAConector.Application.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.Pairing;

public sealed record PairingStartResult(PairingInfo? Pairing, string? Problem);

public sealed class PairingCoordinator : ITelegramPairingInbox {

    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan FinishLifetime = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan KeepFinished = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(3);

    public static readonly IReadOnlyList<string> RequestedRights = [TelegramAdminRights.ManageTopics, TelegramAdminRights.DeleteMessages];

    private const string _telegramChannel = "Telegram";

    private const string _linking = "linking";

    private static readonly TimeSpan _telegramTimeout = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<Session> _sessions = [];
    private readonly ITelegramPairingApi _telegram;
    private readonly IPairingConfigWriter _config;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<PairingCoordinator> _logger;

    public PairingCoordinator(ITelegramPairingApi telegram, IPairingConfigWriter config, IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<PairingCoordinator> logger) {
        _telegram = telegram;
        _config = config;
        _scopeFactory = scopeFactory;
        _time = time;
        _logger = logger;
    }

    public static bool IsKind(string? kind) {
        return kind is PairingKinds.Owner or PairingKinds.Group;
    }

    public bool OwnerPaired { get; private set; }

    public int ActiveCount {
        get {
            _gate.Wait();
            try {
                Purge();
                return _sessions.Count(s => !PairingStates.IsFinal(s.State));
            } finally {
                _gate.Release();
            }
        }
    }

    public async Task<PairingStartResult> StartAsync(string kind, CancellationToken cancellationToken = default) {
        if(!_telegram.IsAvailable) {
            return new PairingStartResult(null, "Telegram está apagado en el bot: guarda el token del bot y reinícialo antes de vincular.");
        }

        string? username;
        using(var timeout = Timeout(cancellationToken)) {
            try {
                username = await _telegram.GetBotUsernameAsync(timeout.Token);
            } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
                _logger.LogWarning(ex, "No pude leer el @usuario del bot para armar el enlace de vinculación.");
                username = null;
            }
        }

        if(string.IsNullOrWhiteSpace(username)) {
            return new PairingStartResult(null, "No pude saber el @usuario del bot: revisa que el token sea válido y que el bot tenga conexión.");
        }

        var code = PairingCodes.NewCode();
        var now = _time.GetUtcNow();
        var session = new Session(PairingCodes.NewId(), kind, PairingCodes.Fingerprint(code), BuildLink(username, kind, code), now + CodeLifetime);
        await _gate.WaitAsync(cancellationToken);
        try {
            Purge();
            foreach(var earlier in _sessions.Where(s => s.Kind == kind && !PairingStates.IsFinal(s.State))) {
                Finish(earlier, PairingStates.Cancelled, now);
            }

            _sessions.Add(session);
            _logger.LogInformation("Vinculación con Telegram iniciada ({Kind}); el código vence en {Minutes} minutos.", kind, CodeLifetime.TotalMinutes);
            return new PairingStartResult(Snapshot(session), null);
        } finally {
            _gate.Release();
        }
    }

    public async Task<PairingInfo?> StatusAsync(string? id, CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            Purge();
            if(Find(id) is not { } session) {
                return null;
            }

            if(session.Kind == PairingKinds.Group && session.GroupChatId != null && session.State is PairingStates.NeedsTopics or PairingStates.NeedsRights
                && _time.GetUtcNow() - session.LastCheck >= RefreshInterval) {
                await RefreshGroupAsync(session, cancellationToken);
            }

            return Snapshot(session);
        } finally {
            _gate.Release();
        }
    }

    public async Task<PairingInfo?> CancelAsync(string? id, CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            Purge();
            if(Find(id) is not { } session) {
                return null;
            }

            if(!PairingStates.IsFinal(session.State)) {
                Finish(session, PairingStates.Cancelled, _time.GetUtcNow());
                _logger.LogInformation("Vinculación con Telegram cancelada ({Kind}).", session.Kind);
            }

            return Snapshot(session);
        } finally {
            _gate.Release();
        }
    }

    public async Task<bool> HandleAsync(TelegramPairingSignal signal, CancellationToken cancellationToken = default) {
        if(signal is TelegramStartCommand start && !PairingCodes.LooksLikeCode(start.Payload)) {
            return false;
        }

        await _gate.WaitAsync(cancellationToken);
        try {
            Purge();
            switch(signal) {
                case TelegramStartCommand command:
                    await RedeemAsync(command, cancellationToken);
                    return true;
                case TelegramChatMigrated migrated:
                    foreach(var session in GroupSessionsIn(migrated.ChatId)) {
                        _logger.LogInformation("El grupo que se está vinculando pasó a supergrupo; sigo con el chat nuevo.");
                        session.GroupChatId = migrated.NewChatId;
                        await RefreshGroupAsync(session, cancellationToken);
                    }

                    return false;
                case TelegramBotMembershipChanged membership:
                    foreach(var session in GroupSessionsIn(membership.ChatId)) {
                        if(membership.Status is "left" or "kicked") {
                            session.Problem = "Sacaron al bot del grupo antes de terminar: genera un enlace nuevo.";
                            Finish(session, PairingStates.Error, _time.GetUtcNow());
                            continue;
                        }

                        await RefreshGroupAsync(session, cancellationToken);
                    }

                    return false;
                default:
                    return false;
            }
        } finally {
            _gate.Release();
        }
    }

    private async Task RedeemAsync(TelegramStartCommand command, CancellationToken cancellationToken) {
        var session = _sessions.FirstOrDefault(s => s.State == PairingStates.Waiting && PairingCodes.Matches(s.CodeFingerprint, command.Payload));
        if(session == null) {
            _logger.LogInformation("Llegó un código de vinculación que no sirve (vencido, usado o desconocido; chat {ChatType}).", command.ChatType);
            await ReplyAsync(command.ChatId, PairingText.InvalidCode, cancellationToken);
            return;
        }

        if(!(session.Kind == PairingKinds.Owner ? command.IsPrivateChat : command.IsGroupChat)) {
            _logger.LogWarning("Llegó un código de vinculación ({Kind}) en un chat que no corresponde ({ChatType}); lo anulo.", session.Kind, command.ChatType);
            session.Problem = PairingText.WrongChat(session.Kind);
            Finish(session, PairingStates.Error, _time.GetUtcNow());
            await ReplyAsync(command.ChatId, PairingText.InvalidCode, cancellationToken);
            return;
        }

        session.State = _linking;
        if(session.Kind == PairingKinds.Owner) {
            await CompleteOwnerAsync(session, command, cancellationToken);
            return;
        }

        session.GroupChatId = command.ChatId;
        session.GroupTitle = command.ChatTitle;
        session.ExpiresAt = _time.GetUtcNow() + FinishLifetime;
        _logger.LogInformation("Bot agregado a un grupo con un código de vinculación válido ({ChatType}).", command.ChatType);
        await RefreshGroupAsync(session, cancellationToken);
    }

    private async Task CompleteOwnerAsync(Session session, TelegramStartCommand command, CancellationToken cancellationToken) {
        var name = string.Join(' ', new[] { command.FirstName, command.LastName }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var displayName = name.Length > 0 ? name : command.Username;
        var userId = command.UserId.ToString(CultureInfo.InvariantCulture);
        session.Owner = new PairedOwnerInfo(userId, displayName, command.Username);
        try {
            _config.AddOwner(command.UserId, displayName);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException) {
            _logger.LogError(ex, "No pude guardar el owner vinculado en la configuración.");
            session.Problem = $"No pude guardar la configuración: {ex.Message}";
            Finish(session, PairingStates.Error, _time.GetUtcNow());
            await ReplyAsync(command.ChatId, PairingText.OwnerSaveFailedReply, cancellationToken);
            return;
        }

        try {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IChatIdentityManager>().EnsureOwnerAsync(_telegramChannel, userId, displayName, cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "Guardé el owner en la configuración, pero no pude registrarlo en la base; queda listo al reiniciar el bot.");
        }

        OwnerPaired = true;
        session.RestartRequired = true;
        Finish(session, PairingStates.Done, _time.GetUtcNow());
        _logger.LogInformation("Owner de Telegram vinculado: usuario {UserId}.", userId);
        await ReplyAsync(command.ChatId, PairingText.OwnerWelcome(displayName), cancellationToken);
    }

    private async Task RefreshGroupAsync(Session session, CancellationToken cancellationToken) {
        if(session.GroupChatId is not { } chatId) {
            return;
        }

        session.LastCheck = _time.GetUtcNow();
        TelegramPairingChat? chat;
        TelegramPairingRights? rights;
        using(var timeout = Timeout(cancellationToken)) {
            try {
                chat = await _telegram.GetChatAsync(chatId, timeout.Token);
                if(chat?.MigratedToChatId is { } newChatId) {
                    chatId = newChatId;
                    session.GroupChatId = newChatId;
                    chat = await _telegram.GetChatAsync(chatId, timeout.Token);
                }

                rights = await _telegram.GetBotRightsAsync(chatId, timeout.Token);
            } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
                _logger.LogWarning(ex, "No pude revisar el grupo que se está vinculando; lo intento en la próxima consulta.");
                if(session.State == _linking) {
                    session.State = PairingStates.NeedsTopics;
                }

                return;
            }
        }

        if(chat != null) {
            session.GroupTitle = chat.Title ?? session.GroupTitle;
            session.TopicsEnabled = chat.IsForum;
        }

        session.Rights = rights;
        var state = !session.TopicsEnabled ? PairingStates.NeedsTopics
            : session.CanManageTopics ? PairingStates.Done
            : PairingStates.NeedsRights;
        if(state == PairingStates.Done && session.SavedChatId != chatId) {
            try {
                _config.SetForumGroup(chatId);
                session.SavedChatId = chatId;
                session.RestartRequired = true;
                _logger.LogInformation("Grupo con temas vinculado y guardado en la configuración.");
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException) {
                _logger.LogError(ex, "No pude guardar el grupo vinculado en la configuración.");
                session.Problem = $"No pude guardar la configuración: {ex.Message}";
                Finish(session, PairingStates.Error, _time.GetUtcNow());
                return;
            }
        }

        if(state == PairingStates.Done) {
            Finish(session, state, _time.GetUtcNow());
        } else {
            session.State = state;
        }

        if(session.AnnouncedState != state) {
            session.AnnouncedState = state;
            await ReplyAsync(chatId, PairingText.GroupNotice(state, session.MissingRights), cancellationToken);
        }
    }

    private async Task ReplyAsync(long chatId, string text, CancellationToken cancellationToken) {
        using var timeout = Timeout(cancellationToken);
        try {
            await _telegram.SendTextAsync(chatId, text, timeout.Token);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "No pude responder en Telegram durante la vinculación.");
        }
    }

    private IEnumerable<Session> GroupSessionsIn(long chatId) {
        return _sessions.Where(s => s.Kind == PairingKinds.Group && s.GroupChatId == chatId && !PairingStates.IsFinal(s.State)).ToList();
    }

    private Session? Find(string? id) {
        return string.IsNullOrEmpty(id) ? null : _sessions.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
    }

    private void Purge() {
        var now = _time.GetUtcNow();
        foreach(var session in _sessions.Where(s => !PairingStates.IsFinal(s.State) && s.ExpiresAt <= now)) {
            if(session.State != PairingStates.Waiting) {
                session.Problem = "Pasó demasiado tiempo sin terminar la vinculación del grupo: genera un enlace nuevo.";
                Finish(session, PairingStates.Error, session.ExpiresAt);
                continue;
            }

            Finish(session, PairingStates.Expired, session.ExpiresAt);
        }

        _sessions.RemoveAll(s => PairingStates.IsFinal(s.State) && s.FinishedAt + KeepFinished <= now);
    }

    private static void Finish(Session session, string state, DateTimeOffset now) {
        session.State = state;
        session.FinishedAt = now;
        session.ExpiresAt = now + KeepFinished;
    }

    private CancellationTokenSource Timeout(CancellationToken cancellationToken) {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(_telegramTimeout);
        return source;
    }

    private static string BuildLink(string username, string kind, string code) {
        var bot = username.TrimStart('@');
        return kind == PairingKinds.Owner
            ? $"https://t.me/{bot}?start={code}"
            : $"https://t.me/{bot}?startgroup={code}&admin={string.Join('+', RequestedRights)}";
    }

    private static PairingInfo Snapshot(Session session) {
        var group = session.GroupChatId is { } chatId
            ? new PairedGroupInfo(chatId.ToString(CultureInfo.InvariantCulture), session.GroupTitle, session.TopicsEnabled, session.Rights?.IsAdministrator == true, session.MissingRights, session.SavedChatId == chatId)
            : null;
        var state = session.State == _linking ? PairingStates.Waiting : session.State;
        var link = session.State == PairingStates.Waiting ? session.Link : null;
        return new PairingInfo(session.Id, session.Kind, state, link, session.ExpiresAt, session.Owner, group, session.RestartRequired,
            PairingText.Status(session.Kind, state, session.Owner, group, session.Problem));
    }

    private sealed class Session(string id, string kind, byte[] codeFingerprint, string link, DateTimeOffset expiresAt) {
        public string Id { get; } = id;

        public string Kind { get; } = kind;

        public byte[] CodeFingerprint { get; } = codeFingerprint;

        public string Link { get; } = link;

        public DateTimeOffset ExpiresAt { get; set; } = expiresAt;

        public DateTimeOffset FinishedAt { get; set; }

        public string State { get; set; } = PairingStates.Waiting;

        public string? AnnouncedState { get; set; }

        public DateTimeOffset LastCheck { get; set; }

        public PairedOwnerInfo? Owner { get; set; }

        public long? GroupChatId { get; set; }

        public string? GroupTitle { get; set; }

        public bool TopicsEnabled { get; set; }

        public TelegramPairingRights? Rights { get; set; }

        public long? SavedChatId { get; set; }

        public bool RestartRequired { get; set; }

        public string? Problem { get; set; }

        public bool CanManageTopics => Rights is { IsAdministrator: true, CanManageTopics: true };

        public IReadOnlyList<string> MissingRights {
            get {
                if(Rights is not { IsAdministrator: true } rights) {
                    return RequestedRights;
                }

                var missing = new List<string>();
                if(!rights.CanManageTopics) {
                    missing.Add(TelegramAdminRights.ManageTopics);
                }

                if(!rights.CanDeleteMessages) {
                    missing.Add(TelegramAdminRights.DeleteMessages);
                }

                return missing;
            }
        }
    }
}
