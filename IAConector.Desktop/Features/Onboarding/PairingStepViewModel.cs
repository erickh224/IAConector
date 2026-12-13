using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public abstract partial class PairingStepViewModel : OnboardingStepViewModel {

    public const string ExpiredText = "Este código venció. Genera otro: duran 10 minutos.";

    private readonly IBotChannel _channel;
    private readonly AdminSessionStore _session;
    private readonly ILinkLauncher _links;
    private readonly IToastService _toasts;
    private bool _retryStart;

    protected PairingStepViewModel(OnboardingViewModel flow, IBotChannel channel, AdminSessionStore session, ILinkLauncher links, IToastService toasts) : base(flow) {
        _channel = channel;
        _session = session;
        _links = links;
        _toasts = toasts;
    }

    public PinViewModel Pin => Flow.Pin;

    public PairingInfo? Pairing { get; private set; }

    [ObservableProperty]
    public partial string? Link { get; private set; }

    [ObservableProperty]
    public partial DateTimeOffset? ExpiresAt { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCode), nameof(IsExpired))]
    public partial QrCardState QrState { get; private set; } = QrCardState.Loading;

    public bool IsExpired => QrState == QrCardState.Expired;

    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    [ObservableProperty]
    public partial bool IsWaiting { get; private set; }

    [ObservableProperty]
    public partial string? DoneText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string? ProblemTitle { get; private set; }

    [ObservableProperty]
    public partial string? ProblemMessage { get; private set; }

    [ObservableProperty]
    public partial string? ProblemActionText { get; private set; }

    [ObservableProperty]
    public partial ICommand? ProblemAction { get; private set; }

    public bool HasProblem => ProblemTitle != null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCode))]
    public partial bool NeedsPin { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCode))]
    public partial bool IsSettled { get; protected set; }

    [ObservableProperty]
    public partial bool IsPaired { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCode))]
    public partial bool IsBlocked { get; private set; }

    public bool ShowsCode => !NeedsPin && !IsSettled && !IsBlocked;

    public string PinTitle => Pin.IsCreating ? "Primero, protege la administración" : "Necesito tu PIN de administración";

    public string PinReason => Pin.IsCreating
        ? "Tu bot ya tiene dueño, así que para vincular algo más necesito un PIN de administración. Créalo ahora: también protege Personas."
        : "Ingresa tu PIN de administración para generar el código.";

    protected abstract string PairingKind { get; }

    protected abstract string WaitingText { get; }

    protected virtual string? ProgressText(PairingInfo info) {
        return info.State == PairingStates.Waiting ? WaitingText : info.Message;
    }

    public override async Task EnterAsync() {
        ClearProblem();
        if(IsSettledByConfiguration()) {
            Pairing = null;
            IsSettled = true;
            RefreshChrome();
            return;
        }

        IsSettled = false;
        if(Pairing is { } current && !PairingStates.IsFinal(current.State) && !NeedsPin) {
            RefreshChrome();
            return;
        }

        await StartPairingAsync();
    }

    public override async Task LeaveAsync() {
        _retryStart = false;
        if(Pairing is { } current && !PairingStates.IsFinal(current.State)) {
            await _channel.CancelPairingAsync(SessionToken(), current.Id);
        }

        if(Pairing is { State: not PairingStates.Done }) {
            Pairing = null;
        }
    }

    public override async Task TickAsync() {
        if(NeedsPin) {
            return;
        }

        if(_retryStart) {
            await StartPairingAsync(true);
            return;
        }

        if(Pairing is not { } current || PairingStates.IsFinal(current.State)) {
            return;
        }

        var result = await _channel.GetPairingAsync(SessionToken(), current.Id);
        if(result.Value is { } info) {
            Show(info);
            return;
        }

        if(result.Error!.Code == LocalControlErrorCodes.NotFound) {
            Show(current with { State = PairingStates.Expired, Link = null });
            return;
        }

        await HandleErrorAsync(result.Error);
    }

    public override async Task OnPinUnlockedAsync() {
        if(!NeedsPin) {
            return;
        }

        NeedsPin = false;
        await StartPairingAsync();
    }

    [RelayCommand]
    private Task RegenerateAsync() {
        return StartPairingAsync();
    }

    [RelayCommand]
    private Task PairAnotherAsync() {
        IsSettled = false;
        return StartPairingAsync();
    }

    [RelayCommand]
    private Task StartBotAgainAsync() {
        return Flow.GoToAsync(OnboardingStep.StartBot);
    }

    [RelayCommand]
    private async Task CopyLinkAsync() {
        if(Link is not { } link) {
            return;
        }

        var problem = await _links.CopyAsync(link);
        _toasts.Show(problem ?? "Enlace copiado", problem == null ? MessageSeverity.Success : MessageSeverity.Error);
    }

    [RelayCommand]
    private void OpenLink() {
        if(Link is { } link && _links.Open(link) is { } problem) {
            _toasts.Show(problem, MessageSeverity.Error);
        }
    }

    protected override bool CanRunPrimary() {
        return !IsBusy && (IsPaired || IsSettled);
    }

    protected virtual bool IsSettledByConfiguration() {
        return false;
    }

    protected virtual void OnShow(PairingInfo info) {
    }

    protected virtual void OnStarting() {
    }

    protected async Task StartPairingAsync(bool quiet = false) {
        if(Pairing is { } previous && !PairingStates.IsFinal(previous.State)) {
            await _channel.CancelPairingAsync(SessionToken(), previous.Id);
        }

        Pairing = null;
        IsPaired = false;
        if(!quiet) {
            ClearProblem();
            Link = null;
            ExpiresAt = null;
            QrState = QrCardState.Loading;
            StatusText = "Generando el código…";
            IsWaiting = true;
            OnStarting();
        }

        RefreshChrome();
        var result = await _channel.StartPairingAsync(SessionToken(), PairingKind);
        if(result.Value is { } info) {
            _retryStart = false;
            ClearProblem();
            Show(info);
            return;
        }

        await HandleErrorAsync(result.Error!);
    }

    private void Show(PairingInfo info) {
        Pairing = info;
        if(info.Link != null) {
            Link = info.Link;
        }

        ExpiresAt = info.ExpiresAt;
        IsPaired = info.State == PairingStates.Done;
        switch(info.State) {
            case PairingStates.Done:
                QrState = QrCardState.Done;
                IsWaiting = false;
                Flow.MarkConfigurationSaved(info.RestartRequired);
                break;
            case PairingStates.Expired or PairingStates.Cancelled:
                QrState = QrCardState.Expired;
                IsWaiting = false;
                StatusText = info.State == PairingStates.Expired ? ExpiredText : "Cancelé ese código. Genera otro para seguir.";
                break;
            case PairingStates.Error:
                QrState = QrCardState.Expired;
                IsWaiting = false;
                StatusText = null;
                SetProblem("La vinculación falló", info.Message, "Reintentar", RegenerateCommand);
                break;
            default:
                QrState = QrCardState.Active;
                IsWaiting = true;
                StatusText = ProgressText(info);
                break;
        }

        OnShow(info);
        RefreshChrome();
    }

    private async Task HandleErrorAsync(LocalControlError error) {
        IsWaiting = false;
        switch(error.Code) {
            case ChannelErrorCodes.BotUnavailable:
                _retryStart = true;
                QrState = QrCardState.Loading;
                StatusText = null;
                SetProblem("Tu bot no está encendido", "Lo necesito encendido para generar el código. Lo reviso cada pocos segundos.", "Encender el bot", StartBotAgainCommand);
                break;
            case LocalControlErrorCodes.PairingUnavailable:
                _retryStart = false;
                QrState = QrCardState.Loading;
                StatusText = null;
                SetProblem("Tu bot no tiene Telegram activo", error.Message, "Volver a encenderlo", StartBotAgainCommand);
                IsBlocked = true;
                break;
            case LocalControlErrorCodes.Unauthorized or LocalControlErrorCodes.PinNotSet:
                _retryStart = false;
                _session.Close();
                ClearProblem();
                StatusText = null;
                NeedsPin = true;
                await Pin.LoadAsync();
                OnPropertyChanged(nameof(PinReason));
                OnPropertyChanged(nameof(PinTitle));
                break;
            default:
                _retryStart = false;
                QrState = QrCardState.Expired;
                StatusText = null;
                SetProblem("No pude generar el código", error.Message, "Reintentar", RegenerateCommand);
                IsBlocked = true;
                break;
        }

        RefreshChrome();
    }

    protected void SetDoneText(string cardText, string statusText) {
        DoneText = cardText;
        StatusText = statusText;
    }

    private void SetProblem(string title, string message, string actionText, ICommand action) {
        ProblemTitle = title;
        ProblemMessage = message;
        ProblemActionText = actionText;
        ProblemAction = action;
    }

    private void ClearProblem() {
        IsBlocked = false;
        ProblemTitle = null;
        ProblemMessage = null;
        ProblemActionText = null;
        ProblemAction = null;
    }

    private string? SessionToken() {
        if(!_session.IsOpen || _session.HasLapsed()) {
            return null;
        }

        _session.Touch();
        return _session.Token;
    }
}
