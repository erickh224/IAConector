using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Status;

public sealed partial class StatusViewModel : ObservableObject, IDisposable {

    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    private readonly IBotChannel _channel;
    private readonly IBotServiceController _controller;
    private readonly IBotEnvironment _environment;
    private readonly IFileLauncher _launcher;
    private readonly IDisposable _ticks;
    private Task? _refresh;

    public StatusViewModel(IBotChannel channel, IBotServiceController controller, IBotEnvironment environment, IFileLauncher launcher, IUiTicker ticker) {
        _channel = channel;
        _controller = controller;
        _environment = environment;
        _launcher = launcher;
        ShowPaths(environment.Current);
        _ticks = ticker.Every(RefreshInterval, () => _ = RefreshAsync());
    }

    public event EventHandler? SetupRequested;

    [ObservableProperty]
    public partial bool Loaded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RestartCommand), nameof(AskStopCommand))]
    public partial bool IsRunning { get; private set; }

    public bool IsStopped => Loaded && !IsRunning;

    [ObservableProperty]
    public partial string Headline { get; private set; } = "Revisando el bot…";

    [ObservableProperty]
    public partial string? Detail { get; private set; }

    [ObservableProperty]
    public partial string Version { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ProcessSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Telegram { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Herdr { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Controller { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PendingRequests { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LastError { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool NeedsSetup { get; private set; }

    [ObservableProperty]
    public partial string ConfigPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LogPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DataPath { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RestartCommand), nameof(AskStopCommand), nameof(ConfirmStopCommand))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingStop { get; private set; }

    [ObservableProperty]
    public partial string? ActionMessage { get; private set; }

    [ObservableProperty]
    public partial bool ActionFailed { get; private set; }

    public Task RefreshAsync() {
        if(_refresh is { IsCompleted: false } running) {
            return running;
        }

        _refresh = RefreshOnceAsync();
        return _refresh;
    }

    public void Dispose() {
        _ticks.Dispose();
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() {
        return RunAsync(ServiceAction.Restart);
    }

    private bool CanStart() => !Busy && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanControlRunning))]
    private Task RestartAsync() {
        return RunAsync(ServiceAction.Restart);
    }

    [RelayCommand(CanExecute = nameof(CanControlRunning))]
    private void AskStop() {
        ConfirmingStop = true;
    }

    private bool CanControlRunning() => !Busy && IsRunning;

    [RelayCommand(CanExecute = nameof(CanConfirmStop))]
    private async Task ConfirmStopAsync() {
        ConfirmingStop = false;
        await RunAsync(ServiceAction.Stop);
    }

    private bool CanConfirmStop() => !Busy;

    [RelayCommand]
    private void CancelStop() {
        ConfirmingStop = false;
    }

    [RelayCommand]
    private void OpenLog() {
        var configured = _environment.Current.Locations.LogFile;
        var target = AppLogFile.Latest(configured) ?? Path.GetDirectoryName(configured) ?? configured;
        var problem = _launcher.Open(target);
        if(problem != null) {
            ShowAction(problem, failed: true);
        }
    }

    [RelayCommand]
    private void OpenSetup() {
        SetupRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task RefreshOnceAsync() {
        var result = await _channel.GetStatusAsync();
        if(result.Value is { } status) {
            ShowRunning(status);
        } else {
            await ShowNotRunningAsync(result.Error);
        }

        Loaded = true;
        OnPropertyChanged(nameof(IsStopped));
    }

    private async Task RunAsync(ServiceAction action) {
        Busy = true;
        ShowAction(action == ServiceAction.Stop ? "Deteniendo el bot…" : "Arrancando el bot…", failed: false);
        try {
            var result = await _controller.RunAsync(action);
            ShowAction(result.Message, !result.Succeeded);
        } finally {
            Busy = false;
        }

        await RefreshAsync();
    }

    private void ShowAction(string message, bool failed) {
        ActionMessage = message;
        ActionFailed = failed;
    }

    private void ShowRunning(BotStatusInfo status) {
        IsRunning = true;
        NeedsSetup = false;
        Headline = "El bot está corriendo";
        Detail = null;
        Version = status.Version;
        ProcessSummary = $"PID {status.ProcessId}, corriendo hace {LocalAdminText.Duration(TimeSpan.FromSeconds(status.UptimeSeconds))} (desde {status.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm})";
        Telegram = LocalAdminText.Telegram(status.Telegram);
        Herdr = LocalAdminText.Herdr(status.Herdr);
        Controller = LocalAdminText.Controller(status.Controller);
        PendingRequests = status.PendingRequests == 0 ? "ninguna" : status.PendingRequests.ToString(System.Globalization.CultureInfo.CurrentCulture);
        LastError = status.LastError is { } error ? $"{error.At.ToLocalTime():yyyy-MM-dd HH:mm} · {error.Summary}" : "ninguno desde que arrancó";
    }

    private async Task ShowNotRunningAsync(LocalControlError? error) {
        IsRunning = false;
        var environment = _environment.Reload();
        ShowPaths(environment);
        NeedsSetup = !environment.HasBotToken;
        Version = ProcessSummary = Telegram = Herdr = Controller = PendingRequests = LastError = string.Empty;
        if(error?.Code != ChannelErrorCodes.BotUnavailable) {
            Headline = "El bot no responde";
            Detail = error?.Message;
            return;
        }

        var state = await _controller.GetStateAsync();
        if(state.Running) {
            Headline = "El bot no responde";
            Detail = state.ProcessId is { } pid
                ? $"Hay un bot corriendo (PID {pid}), pero no contesta por el canal local. Revisa el log o reinícialo."
                : "Hay un bot corriendo, pero no contesta por el canal local. Revisa el log o reinícialo.";
            return;
        }

        Headline = "El bot no está corriendo";
        Detail = NeedsSetup
            ? "Todavía no está configurado: configúralo y después inícialo."
            : environment.EndpointProblem ?? "Inícialo para ver su estado y administrar el acceso.";
    }

    private void ShowPaths(BotEnvironmentSnapshot environment) {
        ConfigPath = environment.Locations.UserConfigFile + (environment.UserConfigExists ? string.Empty : " (todavía no existe)");
        LogPath = environment.Locations.LogFile;
        DataPath = environment.Locations.DataDirectory;
    }
}