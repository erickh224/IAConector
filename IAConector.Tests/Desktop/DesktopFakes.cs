using IAConector.Abstractions.LocalControl;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Desktop;

internal sealed class ManualTicker : IUiTicker {

    private readonly List<(TimeSpan Interval, Action Tick, bool Stopped)> _timers = [];

    public IDisposable Every(TimeSpan interval, Action tick) {
        var index = _timers.Count;
        _timers.Add((interval, tick, false));
        return new Stop(() => _timers[index] = _timers[index] with { Stopped = true });
    }

    public void Fire(TimeSpan interval) {
        foreach(var timer in _timers.Where(t => t.Interval == interval && !t.Stopped).ToList()) {
            timer.Tick();
        }
    }

    private sealed class Stop(Action stop) : IDisposable {
        public void Dispose() => stop();
    }
}

internal sealed class FakeEnvironment : IBotEnvironment {

    public FakeEnvironment(bool hasBotToken = true, string? assistant = "Hermes") {
        var root = Path.Combine(Path.GetTempPath(), "iaconector-tests", "desktop-env");
        Current = new BotEnvironmentSnapshot(
            new BotLocations(Path.Combine(root, "config.json"), Path.Combine(root, "logs", "iaconector.log"), Path.Combine(root, "iaconector.db"), Path.Combine(root, "iaconector.lock"), new LocalControlOptions()),
            null,
            null,
            hasBotToken,
            hasBotToken,
            assistant);
    }

    public BotEnvironmentSnapshot Current { get; set; }

    public int Reloads { get; private set; }

    public BotEnvironmentSnapshot Reload() {
        Reloads++;
        return Current;
    }
}

internal sealed class FakeServiceController : IBotServiceController {

    public List<ServiceAction> Runs { get; } = [];

    public BotProcessState State { get; set; } = new(false, null);

    public ServiceRunResult Result { get; set; } = new(true, "Listo.");

    public Action<ServiceAction>? OnRun { get; set; }

    public AutostartStatus Autostart { get; set; } = AutostartStatus.NotInstalled;

    public ServiceRunResult AutostartResult { get; set; } = new(true, "Listo: el bot arranca solo y vuelve si se cae.");

    public List<bool> AutostartChanges { get; } = [];

    public int AutostartReads { get; private set; }

    public Task<BotProcessState> GetStateAsync(CancellationToken cancellationToken = default) => Task.FromResult(State);

    public Task<ServiceRunResult> RunAsync(ServiceAction action, CancellationToken cancellationToken = default) {
        Runs.Add(action);
        OnRun?.Invoke(action);
        return Task.FromResult(Result);
    }

    public Task<AutostartStatus> GetAutostartAsync(CancellationToken cancellationToken = default) {
        AutostartReads++;
        return Task.FromResult(Autostart);
    }

    public Task<ServiceRunResult> SetAutostartAsync(bool enabled, CancellationToken cancellationToken = default) {
        AutostartChanges.Add(enabled);
        if(AutostartResult.Succeeded) {
            Autostart = enabled ? new AutostartStatus(true, false, false) : AutostartStatus.NotInstalled;
        }

        return Task.FromResult(AutostartResult);
    }
}

internal sealed class FakeLauncher : IFileLauncher {

    public List<string> Opened { get; } = [];

    public string? Open(string path) {
        Opened.Add(path);
        return null;
    }
}

internal sealed class FakeBotChannel : IBotChannel {

    public static readonly LocalControlError NotRunning = new(ChannelErrorCodes.BotUnavailable, "El bot no respondió: ¿está corriendo?");

    public BotStatusInfo? Status { get; set; }

    public PinStateInfo Pin { get; set; } = new(true, null);

    public Func<string, ChannelResult<AdminSessionInfo>> OnUnlock { get; set; } = _ => ChannelResult<AdminSessionInfo>.Success(Session("tok-1"));

    public Func<string, ChannelResult<AdminSessionInfo>> OnCreate { get; set; } = _ => ChannelResult<AdminSessionInfo>.Success(Session("tok-1"));

    public List<AccessPersonInfo> People { get; set; } = [];

    public Func<AccessAction, Guid, string?, ChannelResult<AccessPersonInfo>>? OnChange { get; set; }

    public LocalControlError? ListError { get; set; }

    public List<string> Calls { get; } = [];

    public TaskCompletionSource? StatusGate { get; set; }

    public List<string> TokensUsed { get; } = [];

    public List<string> EndedSessions { get; } = [];

    public int UnlockAttempts { get; private set; }

    public static AdminSessionInfo Session(string token) => new(token, DateTimeOffset.UtcNow.AddHours(8), 15);

    public async Task<ChannelResult<BotStatusInfo>> GetStatusAsync(CancellationToken cancellationToken = default) {
        Calls.Add("status");
        if(StatusGate is { } gate) {
            await gate.Task;
        }
        return Status is { } status ? ChannelResult<BotStatusInfo>.Success(status) : ChannelResult<BotStatusInfo>.Failure(NotRunning);
    }

    public Task<ChannelResult<PinStateInfo>> GetPinStateAsync(CancellationToken cancellationToken = default) {
        Calls.Add("pin.status");
        return Task.FromResult(ChannelResult<PinStateInfo>.Success(Pin));
    }

    public Task<ChannelResult<AdminSessionInfo>> CreatePinAsync(string pin, CancellationToken cancellationToken = default) {
        Calls.Add("pin.set");
        return Task.FromResult(OnCreate(pin));
    }

    public Task<ChannelResult<AdminSessionInfo>> UnlockAsync(string pin, CancellationToken cancellationToken = default) {
        Calls.Add("pin.verify");
        UnlockAttempts++;
        return Task.FromResult(OnUnlock(pin));
    }

    public Task EndSessionAsync(string token, CancellationToken cancellationToken = default) {
        EndedSessions.Add(token);
        return Task.CompletedTask;
    }

    public Task<ChannelResult<IReadOnlyList<AccessPersonInfo>>> ListPeopleAsync(string token, CancellationToken cancellationToken = default) {
        Calls.Add("people.list");
        TokensUsed.Add(token);
        return Task.FromResult(ListError is { } error
            ? ChannelResult<IReadOnlyList<AccessPersonInfo>>.Failure(error)
            : ChannelResult<IReadOnlyList<AccessPersonInfo>>.Success(People.ToList()));
    }

    public Task<ChannelResult<AccessPersonInfo>> ChangeAccessAsync(string token, AccessAction change, Guid personId, string? role, CancellationToken cancellationToken = default) {
        Calls.Add($"access.{change}:{role}");
        TokensUsed.Add(token);
        return Task.FromResult(OnChange!(change, personId, role));
    }

    public Func<string, ChannelResult<PairingInfo>> OnStartPairing { get; set; } = kind => ChannelResult<PairingInfo>.Success(Waiting(kind));

    public Func<string, ChannelResult<PairingInfo>>? OnPairingStatus { get; set; }

    public List<string?> PairingTokens { get; } = [];

    public static PairingInfo Waiting(string kind, string id = "p1") {
        var link = kind == PairingKinds.Owner ? "https://t.me/MiConectorBot?start=iacCODE" : "https://t.me/MiConectorBot?startgroup=iacCODE&admin=manage_topics+delete_messages";
        return new PairingInfo(id, kind, PairingStates.Waiting, link, DateTimeOffset.UtcNow.AddMinutes(10), null, null, false, "Escanea el código.");
    }

    public Task<ChannelResult<PairingInfo>> StartPairingAsync(string? token, string kind, CancellationToken cancellationToken = default) {
        Calls.Add($"pairing.start:{kind}");
        PairingTokens.Add(token);
        return Task.FromResult(OnStartPairing(kind));
    }

    public Task<ChannelResult<PairingInfo>> GetPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default) {
        Calls.Add($"pairing.status:{pairingId}");
        PairingTokens.Add(token);
        return Task.FromResult(OnPairingStatus!(pairingId));
    }

    public Task<ChannelResult<PairingInfo>> CancelPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default) {
        Calls.Add($"pairing.cancel:{pairingId}");
        return Task.FromResult(ChannelResult<PairingInfo>.Success(Waiting(PairingKinds.Owner, pairingId) with { State = PairingStates.Cancelled }));
    }
}

internal sealed class FakeLinks : ILinkLauncher {

    public List<string> Opened { get; } = [];

    public List<string> Copied { get; } = [];

    public string? Open(string url) {
        Opened.Add(url);
        return null;
    }

    public Task<string?> CopyAsync(string text) {
        Copied.Add(text);
        return Task.FromResult<string?>(null);
    }
}

internal sealed class FakeSetupService : IUserSetupService {

    public SetupSnapshot Snapshot { get; set; } = new("C:/temp/config.json", null, false, false, "C:/repos", null, "controlador",
        [new SetupTool("herdr", "C:/bin/herdr.exe", "herdr: C:/bin/herdr.exe"), new SetupTool("claude", null, "claude: no lo encontré en el PATH.")]);

    public TelegramTokenCheck TokenCheck { get; set; } = new(new TelegramBotIdentity(1, "MiConectorBot", "Conector"), null);

    public TelegramChatSearchResult Search { get; set; } = new(new TelegramSetupDetection(5005, "Ana", new TelegramSetupChat(-1001, "Equipo"), null, false, 8), null);

    public SetupSaveResult SaveResult { get; set; } = new(true, null);

    public List<string> TokensChecked { get; } = [];

    public List<SetupForm> Saved { get; } = [];

    public int Forgets { get; private set; }

    public SetupSnapshot Load() => Snapshot;

    public Task<TelegramTokenCheck> UseSavedBotAsync(CancellationToken cancellationToken = default) {
        TokensChecked.Add("(saved)");
        return Task.FromResult(TokenCheck);
    }

    public Task<TelegramTokenCheck> UseNewBotAsync(string token, CancellationToken cancellationToken = default) {
        TokensChecked.Add(token);
        return Task.FromResult(TokenCheck);
    }

    public Task<TelegramChatSearchResult> SearchChatsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Search);

    public void ForgetSeenMessages() => Forgets++;

    public Task<SetupSaveResult> SaveAsync(SetupForm form, CancellationToken cancellationToken = default) {
        Saved.Add(form);
        return Task.FromResult(SaveResult);
    }

    public int BotSaves { get; private set; }

    public List<(string Folder, string Assistant)> Workspaces { get; } = [];

    public Task<SetupSaveResult> SaveBotAsync(CancellationToken cancellationToken = default) {
        BotSaves++;
        return Task.FromResult(SaveResult);
    }

    public Task<SetupSaveResult> SaveWorkspaceAsync(string folder, string assistantName, CancellationToken cancellationToken = default) {
        Workspaces.Add((folder, assistantName));
        return Task.FromResult(SaveResult);
    }
}
internal static class DesktopTestFactory {

    public static OnboardingViewModel Onboarding(IBotChannel channel, AdminSessionStore session, IUiTicker ticker, FakeSetupService? setup = null, FakeSetupProgressStore? progress = null,
        FakeServiceController? controller = null, FakeLinks? links = null, FakeToasts? toasts = null, IBotEnvironment? environment = null, FakeLauncher? files = null) {
        var onboarding = new OnboardingViewModel(setup ?? new FakeSetupService(), progress ?? new FakeSetupProgressStore(), controller ?? new FakeServiceController(), channel, session,
            environment ?? new FakeEnvironment(), links ?? new FakeLinks(), files ?? new FakeLauncher(), toasts ?? new FakeToasts(), ticker, TimeProvider.System);
        onboarding.StartBot.ReplyInterval = TimeSpan.Zero;
        onboarding.Workspace.FolderExists = path => !path.Contains("no-existe", StringComparison.Ordinal);
        return onboarding;
    }
}