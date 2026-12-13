using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class StartBotStepViewModel : OnboardingStepViewModel {

    public const string InstallUrl = "https://github.com/erickh224/IAConector/releases/latest";

    public const int ReplyAttempts = 15;

    private const string _missingBotPrefix = "No encontré el programa iaconector";

    private readonly IUserSetupService _setup;
    private readonly IBotServiceController _controller;
    private readonly IBotChannel _channel;
    private readonly IBotEnvironment _environment;
    private readonly ILinkLauncher _links;
    private readonly IFileLauncher _files;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _run;

    internal StartBotStepViewModel(OnboardingViewModel flow, IUserSetupService setup, IBotServiceController controller, IBotChannel channel, IBotEnvironment environment,
        ILinkLauncher links, IFileLauncher files, TimeProvider time) : base(flow) {
        _setup = setup;
        _controller = controller;
        _channel = channel;
        _environment = environment;
        _links = links;
        _files = files;
        _time = time;
    }

    public override OnboardingStep Kind => OnboardingStep.StartBot;

    public override string Title => "Encendiendo tu bot";

    public override string Description => "Lo inicio con tu token para que puedas vincularte desde Telegram. Tarda unos segundos.";

    public override string? PrimaryText => Failed ? "Reintentar" : null;

    internal TimeSpan ReplyInterval { get; set; } = TimeSpan.FromSeconds(1);

    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial string PhaseText { get; private set; } = "Guardando el token…";

    [ObservableProperty]
    public partial ChecklistState SaveState { get; private set; }

    [ObservableProperty]
    public partial ChecklistState StartState { get; private set; }

    [ObservableProperty]
    public partial ChecklistState ReplyState { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText))]
    public partial bool Failed { get; private set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool BotMissing { get; private set; }

    public override Task EnterAsync() {
        return RunAsync();
    }

    public override Task LeaveAsync() {
        _run?.Cancel();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void OpenInstallGuide() {
        if(_links.Open(InstallUrl) is { } problem) {
            ErrorMessage = problem;
        }
    }

    [RelayCommand]
    private void OpenLog() {
        var configured = _environment.Current.Locations.LogFile;
        var target = AppLogFile.Latest(configured) ?? Path.GetDirectoryName(configured) ?? configured;
        if(_files.Open(target) is { } problem) {
            ErrorMessage = problem;
        }
    }

    protected override Task RunPrimaryAsync() {
        return RunAsync();
    }

    protected override bool CanRunPrimary() {
        return Failed && !IsBusy;
    }

    private async Task RunAsync() {
        _run?.Cancel();
        using var run = new CancellationTokenSource();
        _run = run;
        IsBusy = true;
        Failed = false;
        ErrorTitle = null;
        ErrorMessage = null;
        BotMissing = false;
        SaveState = ChecklistState.Active;
        StartState = ChecklistState.Pending;
        ReplyState = ChecklistState.Pending;
        Progress = 8;
        PhaseText = "Guardando el token…";
        RefreshChrome();
        try {
            if(await StartAsync(run.Token)) {
                await Flow.StepFinishedAsync(OnboardingStep.StartBot);
            }
        } catch(OperationCanceledException) when(run.IsCancellationRequested) {
        } finally {
            if(_run == run) {
                _run = null;
            }

            IsBusy = false;
            RefreshChrome();
        }
    }

    private async Task<bool> StartAsync(CancellationToken cancellationToken) {
        var savedNow = false;
        if(Flow.PendingBotSave) {
            var saved = await _setup.SaveBotAsync(cancellationToken);
            if(!saved.Saved) {
                SaveState = ChecklistState.Error;
                return Fail("No pude guardar el token", saved.Problem ?? "Revisa que la carpeta de configuración se pueda escribir y reintenta.");
            }

            Flow.PendingBotSave = false;
            savedNow = true;
            Flow.MarkConfigurationSaved(false);
        }

        SaveState = ChecklistState.Done;
        StartState = ChecklistState.Active;
        Progress = 40;
        PhaseText = "Iniciando el bot…";
        if(savedNow || !await TelegramIsUpAsync(cancellationToken)) {
            var started = await _controller.RunAsync(ServiceAction.Restart, cancellationToken);
            if(!started.Succeeded) {
                StartState = ChecklistState.Error;
                BotMissing = started.Message.StartsWith(_missingBotPrefix, StringComparison.Ordinal);
                return BotMissing
                    ? Fail("No encontré el bot instalado", "Instala IAConector en este PC y reintenta. La app de escritorio solo lo administra.")
                    : Fail("No pude iniciar el bot", started.Message);
            }
        }

        StartState = ChecklistState.Done;
        ReplyState = ChecklistState.Active;
        Progress = 72;
        PhaseText = "Esperando a que responda…";
        for(var attempt = 1; attempt <= ReplyAttempts; attempt++) {
            cancellationToken.ThrowIfCancellationRequested();
            var status = await _channel.GetStatusAsync(cancellationToken);
            if(status.Value is { } info) {
                if(info.Telegram.Mode == TelegramModes.Disabled) {
                    ReplyState = ChecklistState.Error;
                    return Fail("Tu bot no tiene Telegram activo", "Arrancó, pero Telegram está apagado en su configuración, así que no puede vincularte. Revisa el log y reintenta.");
                }

                ReplyState = ChecklistState.Done;
                Progress = 100;
                PhaseText = "Tu bot está encendido";
                return true;
            }

            if(attempt < ReplyAttempts) {
                await Task.Delay(ReplyInterval, _time, cancellationToken);
            }
        }

        ReplyState = ChecklistState.Error;
        return Fail("El bot no respondió", $"Lo inicié, pero no contestó en {ReplyAttempts} segundos. Revisa el log y reintenta.");
    }

    private async Task<bool> TelegramIsUpAsync(CancellationToken cancellationToken) {
        var status = await _channel.GetStatusAsync(cancellationToken);
        return status.Value is { } info && info.Telegram.Mode != TelegramModes.Disabled;
    }

    private bool Fail(string title, string message) {
        Failed = true;
        ErrorTitle = title;
        ErrorMessage = message;
        PhaseText = "No pude terminar de encenderlo";
        return false;
    }
}
