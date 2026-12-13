using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Modules.Pairing;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public enum OnboardingOutcome {
    Completed,
    Exited,
    Saved,
    Cancelled
}

public sealed class OnboardingClosedEventArgs : EventArgs {

    public OnboardingClosedEventArgs(OnboardingOutcome outcome, bool restartRequired) {
        Outcome = outcome;
        RestartRequired = restartRequired;
    }

    public OnboardingOutcome Outcome { get; }

    public bool RestartRequired { get; }
}

public sealed partial class OnboardingViewModel : ObservableObject, IOnboardingFlow, IDisposable {

    public static readonly TimeSpan PollInterval = PairingCoordinator.RefreshInterval;

    private static readonly string[] _stageTitles = ["Bot", "Tú", "Grupo", "Espacio", "Listo"];

    private readonly ISetupProgressStore _progress;
    private readonly IDisposable _poll;
    private bool _ticking;
    private bool _paused;

    public OnboardingViewModel(IUserSetupService setup, ISetupProgressStore progress, IBotServiceController controller, IBotChannel channel, AdminSessionStore session,
        IBotEnvironment environment, ILinkLauncher links, IFileLauncher files, IToastService toasts, IUiTicker ticker, TimeProvider time) {
        _progress = progress;
        Progress = progress.Read();
        Time = time;
        Pin = new PinViewModel(channel, session, time, ticker);
        Pin.Unlocked += async (_, _) => await Current.OnPinUnlockedAsync();
        Welcome = new WelcomeStepViewModel(this, setup, links);
        Bot = new BotStepViewModel(this, setup, links, toasts);
        StartBot = new StartBotStepViewModel(this, setup, controller, channel, environment, links, files, time);
        Owner = new OwnerStepViewModel(this, channel, session, links, toasts);
        Group = new GroupStepViewModel(this, channel, session, links, toasts, progress);
        Workspace = new WorkspaceStepViewModel(this, setup, progress);
        Protect = new ProtectStepViewModel(this);
        Done = new DoneStepViewModel(this, progress, controller);
        Current = Welcome;
        _poll = ticker.Every(PollInterval, () => _ = TickAsync());
    }

    public event EventHandler<OnboardingClosedEventArgs>? Closed;

    public event EventHandler? ConfigurationSaved;

    public event EventHandler? ManualSetupRequested;

    public PinViewModel Pin { get; }

    public WelcomeStepViewModel Welcome { get; }

    public BotStepViewModel Bot { get; }

    public StartBotStepViewModel StartBot { get; }

    public OwnerStepViewModel Owner { get; }

    public GroupStepViewModel Group { get; }

    public WorkspaceStepViewModel Workspace { get; }

    public ProtectStepViewModel Protect { get; }

    public DoneStepViewModel Done { get; }

    public SetupProgress Progress { get; private set; }

    public bool NeedsSetup => !Progress.IsComplete;

    public bool IsActive { get; private set; }

    public bool RestartRequired { get; private set; }

    public bool PendingBotSave { get; set; }

    public string? LinkedGroupTitle { get; set; }

    internal TimeProvider Time { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackCommand), nameof(BackText), nameof(BackIsCancel), nameof(ExitCommand))]
    public partial OnboardingStepViewModel Current { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackCommand), nameof(BackText), nameof(BackIsCancel), nameof(ExitCommand))]
    public partial bool IsShortFlow { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<StepperStep>? Steps { get; private set; }

    public ICommand? BackCommand => HasBack() ? GoBackCommand : null;

    public bool BackIsCancel => IsShortFlow && Current.Kind != OnboardingStep.StartBot;

    public string BackText => BackIsCancel ? "Cancelar" : "Atrás";

    public ICommand? ExitCommand => IsShortFlow || Done.IsSaved ? null : LeaveCommand;

    public static OnboardingStep StartingStep(SetupProgress progress) {
        return progress switch {
            { LoadProblem: not null } or { HasBotToken: false } => OnboardingStep.Welcome,
            { HasOwners: false } => OnboardingStep.Owner,
            { GroupSettled: false } => OnboardingStep.Group,
            { HasWorkspace: false } => OnboardingStep.Workspace,
            _ => OnboardingStep.Done
        };
    }

    public SetupProgress RefreshProgress() {
        Progress = _progress.Read();
        OnPropertyChanged(nameof(NeedsSetup));
        return Progress;
    }

    public Task BeginAsync() {
        var progress = RefreshProgress();
        return StartAsync(false, StartingStep(progress));
    }

    public async Task ResumeAsync() {
        if(!IsActive || IsShortFlow) {
            await BeginAsync();
            return;
        }

        if(_paused) {
            _paused = false;
            await Current.EnterAsync();
        }
    }

    public async Task PauseAsync() {
        if(IsActive && !_paused) {
            _paused = true;
            await Current.LeaveAsync();
        }
    }

    public Task RestartGuidedSetupAsync() {
        RefreshProgress();
        return StartAsync(false, OnboardingStep.Welcome);
    }

    public Task BeginShortFlowAsync(OnboardingStep step) {
        if(step is not (OnboardingStep.Bot or OnboardingStep.Owner or OnboardingStep.Group or OnboardingStep.Workspace)) {
            throw new ArgumentOutOfRangeException(nameof(step), step, "Solo Bot, Owner, Group y Workspace tienen flujo corto.");
        }

        RefreshProgress();
        return StartAsync(true, step);
    }

    public void Open(OnboardingRequest request) {
        _ = OpenAsync(request);
    }

    public void Pause() {
        _ = PauseAsync();
    }

    public void Continue() {
        _ = ResumeAsync();
    }

    public async Task OpenAsync(OnboardingRequest request) {
        switch(request.Section) {
            case null when request.StartOver:
                await RestartGuidedSetupAsync();
                return;
            case null:
                await ResumeAsync();
                return;
            case OnboardingSection.Bot:
                await BeginShortFlowAsync(OnboardingStep.Bot);
                return;
            case OnboardingSection.Owner:
                await BeginShortFlowAsync(OnboardingStep.Owner);
                return;
            case OnboardingSection.Group:
                await BeginShortFlowAsync(OnboardingStep.Group);
                return;
            case OnboardingSection.Claude:
                await BeginShortFlowAsync(OnboardingStep.Workspace);
                Workspace.ShowAdvanced = true;
                return;
            default:
                await BeginShortFlowAsync(OnboardingStep.Workspace);
                return;
        }
    }

    public void Dispose() {
        _poll.Dispose();
        Pin.Dispose();
    }

    internal async Task GoToAsync(OnboardingStep step) {
        _paused = false;
        await Current.LeaveAsync();
        Current = StepFor(step);
        RefreshChrome();
        await Current.EnterAsync();
    }

    internal async Task StepFinishedAsync(OnboardingStep finished) {
        if(IsShortFlow && finished != OnboardingStep.Bot) {
            await CloseAsync(OnboardingOutcome.Saved);
            return;
        }

        switch(finished) {
            case OnboardingStep.Welcome:
                await GoToAsync(OnboardingStep.Bot);
                return;
            case OnboardingStep.Bot:
                await GoToAsync(OnboardingStep.StartBot);
                return;
            case OnboardingStep.StartBot:
                await GoToAsync(OnboardingStep.Owner);
                return;
            case OnboardingStep.Owner:
                await GoToAsync(OnboardingStep.Group);
                return;
            case OnboardingStep.Group:
                await GoToAsync(OnboardingStep.Workspace);
                return;
            case OnboardingStep.Workspace:
                await GoToAsync(await Protect.IsNeededAsync() ? OnboardingStep.Protect : OnboardingStep.Done);
                return;
            case OnboardingStep.Protect:
                await GoToAsync(OnboardingStep.Done);
                return;
            default:
                await CloseAsync(OnboardingOutcome.Completed);
                return;
        }
    }

    internal async Task CloseAsync(OnboardingOutcome outcome) {
        await Current.LeaveAsync();
        _paused = false;
        IsActive = false;
        var restart = RestartRequired;
        RestartRequired = false;
        RefreshProgress();
        Closed?.Invoke(this, new OnboardingClosedEventArgs(outcome, restart));
    }

    internal void MarkConfigurationSaved(bool restartRequired) {
        RestartRequired |= restartRequired;
        RefreshProgress();
        ConfigurationSaved?.Invoke(this, EventArgs.Empty);
    }

    internal void MarkRestarted() {
        RestartRequired = false;
    }

    internal void RequestManualSetup() {
        ManualSetupRequested?.Invoke(this, EventArgs.Empty);
    }

    internal void RefreshChrome() {
        OnPropertyChanged(nameof(BackCommand));
        OnPropertyChanged(nameof(BackText));
        OnPropertyChanged(nameof(BackIsCancel));
        OnPropertyChanged(nameof(ExitCommand));
        Steps = IsShortFlow || Current.Kind == OnboardingStep.Welcome ? null : BuildSteps();
    }

    [RelayCommand]
    private async Task GoBackAsync() {
        if(IsShortFlow && Current.Kind != OnboardingStep.StartBot) {
            await CloseAsync(OnboardingOutcome.Cancelled);
            return;
        }

        if(PreviousStep() is { } previous) {
            await GoToAsync(previous);
        }
    }

    [RelayCommand]
    private Task LeaveAsync() {
        return CloseAsync(OnboardingOutcome.Exited);
    }

    private async Task StartAsync(bool shortFlow, OnboardingStep step) {
        await Current.LeaveAsync();
        _paused = false;
        IsActive = true;
        IsShortFlow = shortFlow;
        RestartRequired = false;
        PendingBotSave = false;
        Bot.Reset();
        Workspace.Reset();
        Done.Reset();
        Current = StepFor(step);
        RefreshChrome();
        await Current.EnterAsync();
    }

    private async Task TickAsync() {
        if(_ticking || !IsActive || _paused) {
            return;
        }

        _ticking = true;
        try {
            await Current.TickAsync();
        } finally {
            _ticking = false;
        }
    }

    private bool HasBack() {
        return Current.AllowsBack && (IsShortFlow || PreviousStep() != null);
    }

    private OnboardingStep? PreviousStep() {
        return Current.Kind switch {
            OnboardingStep.Bot => OnboardingStep.Welcome,
            OnboardingStep.StartBot => OnboardingStep.Bot,
            OnboardingStep.Owner => OnboardingStep.Bot,
            OnboardingStep.Group => OnboardingStep.Owner,
            OnboardingStep.Workspace => OnboardingStep.Group,
            OnboardingStep.Protect => OnboardingStep.Workspace,
            OnboardingStep.Done => Protect.WasShown ? OnboardingStep.Protect : OnboardingStep.Workspace,
            _ => null
        };
    }

    private OnboardingStepViewModel StepFor(OnboardingStep step) {
        return step switch {
            OnboardingStep.Welcome => Welcome,
            OnboardingStep.Bot => Bot,
            OnboardingStep.StartBot => StartBot,
            OnboardingStep.Owner => Owner,
            OnboardingStep.Group => Group,
            OnboardingStep.Workspace => Workspace,
            OnboardingStep.Protect => Protect,
            _ => Done
        };
    }

    private IReadOnlyList<StepperStep> BuildSteps() {
        var stage = Current.Kind switch {
            OnboardingStep.Bot or OnboardingStep.StartBot => 0,
            OnboardingStep.Owner => 1,
            OnboardingStep.Group => 2,
            OnboardingStep.Workspace => 3,
            _ => 4
        };
        var finished = Current.Kind == OnboardingStep.Done && Done.IsSaved;
        return _stageTitles.Select((title, index) => new StepperStep(title,
            finished || index < stage ? StepState.Done : index == stage ? StepState.Current : StepState.Pending)).ToList();
    }
}
