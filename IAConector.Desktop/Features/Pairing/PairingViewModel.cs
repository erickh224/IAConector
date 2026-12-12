using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Pairing;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Pairing;

public enum PairingStep {
    Bot,
    Owner,
    Group,
    Workspace,
    Finished
}

public sealed partial class PairingViewModel : ObservableObject, IDisposable {

    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly IUserSetupService _setup;
    private readonly IBotServiceController _controller;
    private readonly IBotChannel _channel;
    private readonly AdminSessionStore _session;
    private readonly IQrCodeRenderer _qr;
    private readonly ILinkLauncher _links;
    private readonly IDisposable _poll;
    private bool _polling;
    private bool _waitingForBot;

    public PairingViewModel(IUserSetupService setup, IBotServiceController controller, IBotChannel channel, AdminSessionStore session, PinViewModel pin, IQrCodeRenderer qr, ILinkLauncher links, IUiTicker ticker) {
        _setup = setup;
        _controller = controller;
        _channel = channel;
        _session = session;
        _qr = qr;
        _links = links;
        Pin = pin;
        Pin.Unlocked += async (_, _) => await OnUnlockedAsync();
        BotFatherQr = qr.Png(PairingText.BotFatherUrl);
        _poll = ticker.Every(PollInterval, () => _ = PollAsync());
    }

    public event EventHandler? ConfigurationSaved;

    public PinViewModel Pin { get; }

    public byte[] BotFatherQr { get; }

    public string BotFatherUrl => PairingText.BotFatherUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBotStep), nameof(IsOwnerStep), nameof(IsGroupStep), nameof(IsWorkspaceStep), nameof(IsFinished), nameof(IsPairingStep), nameof(StepTitle))]
    public partial PairingStep Step { get; private set; } = PairingStep.Bot;

    public bool IsBotStep => Step == PairingStep.Bot;

    public bool IsOwnerStep => Step == PairingStep.Owner;

    public bool IsGroupStep => Step == PairingStep.Group;

    public bool IsPairingStep => Step is PairingStep.Owner or PairingStep.Group;

    public bool IsWorkspaceStep => Step == PairingStep.Workspace;

    public bool IsFinished => Step == PairingStep.Finished;

    public string StepTitle => Step switch {
        PairingStep.Bot => "Paso 1 de 4 · Tu bot de Telegram",
        PairingStep.Owner => "Paso 2 de 4 · Vincula tu Telegram",
        PairingStep.Group => "Paso 3 de 4 · Vincula el grupo con temas",
        PairingStep.Workspace => "Paso 4 de 4 · Carpeta y asistente",
        _ => "Listo"
    };

    [ObservableProperty]
    public partial bool HasSavedBot { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ValidateTokenCommand))]
    public partial string Token { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? BotMessage { get; private set; }

    [ObservableProperty]
    public partial bool BotFailed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ValidateTokenCommand), nameof(KeepSavedBotCommand), nameof(NewCodeCommand), nameof(SaveWorkspaceCommand))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLink))]
    [NotifyCanExecuteChangedFor(nameof(CopyLinkCommand), nameof(OpenLinkCommand))]
    public partial string? Link { get; private set; }

    public bool HasLink => Link != null;

    [ObservableProperty]
    public partial byte[]? LinkQr { get; private set; }

    [ObservableProperty]
    public partial string? PairingMessage { get; private set; }

    [ObservableProperty]
    public partial bool PairingFailed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool PairingDone { get; private set; }

    [ObservableProperty]
    public partial string? ExpiresText { get; private set; }

    [ObservableProperty]
    public partial bool NeedsPin { get; private set; }

    [ObservableProperty]
    public partial string? CopyMessage { get; private set; }

    [ObservableProperty]
    public partial string Folder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AssistantName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? FinishMessage { get; private set; }

    [ObservableProperty]
    public partial bool FinishFailed { get; private set; }

    public PairingInfo? Current { get; private set; }

    public void Activate() {
        if(Step != PairingStep.Bot || Busy) {
            return;
        }

        var snapshot = _setup.Load();
        HasSavedBot = snapshot.HasSavedToken;
        Folder = snapshot.SuggestedFolder;
        AssistantName = snapshot.SuggestedAssistantName;
    }

    public void Dispose() {
        _poll.Dispose();
    }

    [RelayCommand]
    private void OpenBotFather() {
        BotMessage = _links.Open(PairingText.BotFatherUrl);
        BotFailed = BotMessage != null;
    }

    [RelayCommand(CanExecute = nameof(CanValidateToken))]
    private async Task ValidateTokenAsync() {
        var typed = Token;
        Token = string.Empty;
        Busy = true;
        BotFailed = false;
        BotMessage = "Validando con Telegram…";
        try {
            var check = await _setup.UseNewBotAsync(typed);
            if(check.Bot is not { } bot) {
                BotFailed = true;
                BotMessage = check.Problem;
                return;
            }

            var saved = await _setup.SaveBotAsync();
            if(!saved.Saved) {
                BotFailed = true;
                BotMessage = saved.Problem;
                return;
            }

            BotMessage = $"Listo: el bot es @{bot.Username}. Lo inicio con el token nuevo…";
            ConfigurationSaved?.Invoke(this, EventArgs.Empty);
            if(!await RestartBotAsync()) {
                return;
            }

            await GoToAsync(PairingStep.Owner);
        } finally {
            Busy = false;
        }
    }

    private bool CanValidateToken() => !Busy && !string.IsNullOrWhiteSpace(Token);

    [RelayCommand(CanExecute = nameof(CanKeepSavedBot))]
    private async Task KeepSavedBotAsync() {
        Busy = true;
        try {
            var state = await _controller.GetStateAsync();
            if(!state.Running && !await RestartBotAsync()) {
                return;
            }

            await GoToAsync(PairingStep.Owner);
        } finally {
            Busy = false;
        }
    }

    private bool CanKeepSavedBot() => !Busy;

    [RelayCommand(CanExecute = nameof(HasLink))]
    private async Task CopyLinkAsync() {
        if(Link is { } link) {
            CopyMessage = await _links.CopyAsync(link) ?? "Copié el enlace: ábrelo en el teléfono donde usas Telegram.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasLink))]
    private void OpenLink() {
        if(Link is { } link) {
            CopyMessage = _links.Open(link);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRestartPairing))]
    private Task NewCodeAsync() {
        return StartPairingAsync();
    }

    private bool CanRestartPairing() => !Busy;

    [RelayCommand(CanExecute = nameof(PairingDone))]
    private Task NextAsync() {
        return GoToAsync(Step == PairingStep.Owner ? PairingStep.Group : PairingStep.Workspace);
    }

    [RelayCommand]
    private async Task SkipGroupAsync() {
        await CancelCurrentAsync();
        await GoToAsync(PairingStep.Workspace);
    }

    [RelayCommand(CanExecute = nameof(CanSaveWorkspace))]
    private async Task SaveWorkspaceAsync() {
        Busy = true;
        try {
            var saved = await _setup.SaveWorkspaceAsync(Folder, AssistantName);
            if(!saved.Saved) {
                FinishFailed = true;
                FinishMessage = saved.Problem;
                return;
            }

            ConfigurationSaved?.Invoke(this, EventArgs.Empty);
            var result = await _controller.RunAsync(ServiceAction.Restart);
            FinishFailed = !result.Succeeded;
            FinishMessage = result.Succeeded
                ? "Listo: guardé la configuración y reinicié el bot para que la use. Ya puedes escribirle desde Telegram."
                : $"Guardé la configuración, pero no pude reiniciar el bot: {result.Message}";
            Step = PairingStep.Finished;
        } finally {
            Busy = false;
        }
    }

    private bool CanSaveWorkspace() => !Busy;

    [RelayCommand]
    private async Task StartOverAsync() {
        await CancelCurrentAsync();
        ClearPairing();
        Step = PairingStep.Bot;
        FinishMessage = null;
        Activate();
    }

    public async Task PollAsync() {
        if(_polling || !IsPairingStep || NeedsPin) {
            return;
        }

        _polling = true;
        try {
            if(_waitingForBot) {
                await StartPairingAsync();
                return;
            }

            if(Current is not { } current || PairingStates.IsFinal(current.State)) {
                return;
            }

            var result = await _channel.GetPairingAsync(SessionToken(), current.Id);
            if(result.Value is { } info) {
                Show(info);
                return;
            }

            await ShowErrorAsync(result.Error!);
        } finally {
            _polling = false;
        }
    }

    private async Task GoToAsync(PairingStep step) {
        ClearPairing();
        Step = step;
        if(IsPairingStep) {
            await StartPairingAsync();
        }
    }

    private async Task StartPairingAsync() {
        var kind = Step == PairingStep.Owner ? PairingKinds.Owner : PairingKinds.Group;
        await CancelCurrentAsync();
        var result = await _channel.StartPairingAsync(SessionToken(), kind);
        if(result.Value is { } info) {
            _waitingForBot = false;
            Show(info);
            return;
        }

        await ShowErrorAsync(result.Error!);
    }

    private void Show(PairingInfo info) {
        Current = info;
        if(info.Link != Link) {
            Link = info.Link;
            LinkQr = info.Link is { } link ? _qr.Png(link) : null;
        }

        ExpiresText = info.State == PairingStates.Waiting ? $"El código vence a las {info.ExpiresAt.ToLocalTime():HH:mm} y sirve una sola vez." : null;
        PairingMessage = info.Message;
        PairingFailed = info.State is PairingStates.Expired or PairingStates.Error;
        PairingDone = info.State == PairingStates.Done;
    }

    private async Task ShowErrorAsync(LocalControlError error) {
        switch(error.Code) {
            case ChannelErrorCodes.BotUnavailable:
                _waitingForBot = true;
                PairingFailed = false;
                PairingMessage = "Esperando a que el bot arranque…";
                return;
            case LocalControlErrorCodes.Unauthorized or LocalControlErrorCodes.PinNotSet:
                _session.Close();
                NeedsPin = true;
                PairingMessage = null;
                await Pin.LoadAsync(error.Message);
                return;
            default:
                _waitingForBot = false;
                PairingFailed = true;
                PairingMessage = error.Message;
                return;
        }
    }

    private async Task OnUnlockedAsync() {
        if(!NeedsPin) {
            return;
        }

        NeedsPin = false;
        if(IsPairingStep) {
            await StartPairingAsync();
        }
    }

    private async Task<bool> RestartBotAsync() {
        var result = await _controller.RunAsync(ServiceAction.Restart);
        if(result.Succeeded) {
            return true;
        }

        BotFailed = true;
        BotMessage = $"No pude iniciar el bot: {result.Message}";
        return false;
    }

    private async Task CancelCurrentAsync() {
        if(Current is { } current && !PairingStates.IsFinal(current.State)) {
            await _channel.CancelPairingAsync(SessionToken(), current.Id);
        }

        Current = null;
    }

    private void ClearPairing() {
        Current = null;
        Link = null;
        LinkQr = null;
        ExpiresText = null;
        PairingMessage = null;
        PairingFailed = false;
        PairingDone = false;
        CopyMessage = null;
        NeedsPin = false;
        _waitingForBot = false;
    }

    private string? SessionToken() {
        return _session.IsOpen && !_session.HasLapsed() ? _session.Token : null;
    }
}
