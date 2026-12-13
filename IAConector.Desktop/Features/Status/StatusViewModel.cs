using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Desktop.Features.Status;

public sealed record StatusServices(
    IBotChannel Channel,
    IBotServiceController Controller,
    IBotEnvironment Environment,
    IBotSettingsReader Settings,
    IFileLauncher Files,
    ILinkLauncher Links,
    IDialogService Dialogs,
    IToastService Toasts,
    TimeProvider Time,
    IUiTicker Ticker,
    IUpdateCoordinator Updates);

public sealed partial class StatusViewModel : ObservableObject, IDisposable {

    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan AutostartRefreshInterval = TimeSpan.FromSeconds(30);
    private readonly StatusServices _services;
    private readonly IDisposable _ticks;
    private Task? _refresh;
    private DateTimeOffset? _autostartCheckedAt;

    public StatusViewModel(StatusServices services) {
        _services = services;
        var installation = services.Updates.Installation;
        InstalledVersion = installation.IsInstalled ? $"{installation.Version} (instalador de Windows)" : $"{installation.Version} (sin instalador)";
        ShowPaths(services.Environment.Current);
        ShowSettings(services.Settings.Read());
        _ticks = services.Ticker.Every(RefreshInterval, () => _ = RefreshAsync());
    }

    public event EventHandler? SetupRequested;

    public string InstalledVersion { get; }

    public event EventHandler? ReviewRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped), nameof(ShowsCards), nameof(ShowsOffline))]
    public partial bool Loaded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped), nameof(ShowsCards), nameof(ShowsOffline))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RestartCommand), nameof(AskStopCommand))]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped), nameof(StartText))]
    public partial bool IsUnresponsive { get; private set; }

    public bool IsStopped => Loaded && !IsRunning;

    public bool ShowsCards => IsRunning;

    public bool ShowsOffline => Loaded && !IsRunning;

    public string StartText => IsUnresponsive ? "Reiniciar" : "Iniciar";

    [ObservableProperty]
    public partial StatusKind StateKind { get; private set; } = StatusKind.Busy;

    [ObservableProperty]
    public partial string StateText { get; private set; } = "Revisando…";

    [ObservableProperty]
    public partial string Headline { get; private set; } = "Revisando el bot…";

    [ObservableProperty]
    public partial string? Detail { get; private set; }

    [ObservableProperty]
    public partial string Version { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ProcessSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial StatusKind TelegramKind { get; private set; }

    [ObservableProperty]
    public partial string Telegram { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? TelegramDetail { get; private set; }

    [ObservableProperty]
    public partial string BotName { get; private set; } = "Sin bot";

    [ObservableProperty]
    public partial string Owners { get; private set; } = "Sin dueño";

    [ObservableProperty]
    public partial string Group { get; private set; } = "Sin grupo";

    [ObservableProperty]
    public partial StatusKind HerdrKind { get; private set; }

    [ObservableProperty]
    public partial string Herdr { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? HerdrDetail { get; private set; }

    [ObservableProperty]
    public partial string WorkspaceFolder { get; private set; } = "Sin carpeta";

    [ObservableProperty]
    public partial StatusKind ControllerKind { get; private set; }

    [ObservableProperty]
    public partial string Controller { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ControllerDetail { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPending), nameof(PendingText))]
    public partial int PendingCount { get; private set; }

    public bool HasPending => PendingCount > 0;

    public string PendingText => PendingCount switch {
        0 => "Nadie espera respuesta por ahora.",
        1 => "Una persona espera que la apruebes.",
        _ => $"{PendingCount} personas esperan que las apruebes."
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastError))]
    public partial string? LastError { get; private set; }

    [ObservableProperty]
    public partial string? LastErrorTitle { get; private set; }

    public bool HasLastError => LastError != null;

    [ObservableProperty]
    public partial bool AdminPinConfigured { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SetupMissingText))]
    public partial bool NeedsSetup { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SetupMissingText))]
    public partial IReadOnlyList<string> MissingParts { get; private set; } = [];

    public string SetupMissingText => MissingParts.Count switch {
        0 => string.Empty,
        1 => $"Te falta {MissingParts[0]}. El asistente retoma donde lo dejaste.",
        _ => $"Te faltan {Join(MissingParts)}. El asistente retoma donde lo dejaste."
    };

    [ObservableProperty]
    public partial string ConfigPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LogPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DataPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AutostartSummary { get; private set; } = "Revisando…";

    [ObservableProperty]
    public partial string SupervisorSummary { get; private set; } = "Revisando…";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RestartCommand), nameof(AskStopCommand))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial string? BusyText { get; private set; }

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
    private async Task AskStopAsync() {
        var confirmed = await _services.Dialogs.ConfirmAsync(new ConfirmRequest(
            "¿Detienes el bot?",
            "Deja de responder en Telegram hasta que lo inicies de nuevo.",
            "Detener el bot",
            isDestructive: true));
        if(confirmed) {
            await RunAsync(ServiceAction.Stop);
        }
    }

    private bool CanControlRunning() => !Busy && IsRunning;

    [RelayCommand]
    private void OpenLog() {
        var configured = _services.Environment.Current.Locations.LogFile;
        var target = AppLogFile.Latest(configured) ?? Path.GetDirectoryName(configured) ?? configured;
        ShowProblem(_services.Files.Open(target));
    }

    [RelayCommand]
    private void OpenFolder(string? path) {
        if(string.IsNullOrWhiteSpace(path)) {
            return;
        }

        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path;
        ShowProblem(_services.Files.Open(folder));
    }

    [RelayCommand]
    private async Task CopyLastErrorAsync() {
        if(LastError is not { } error) {
            return;
        }

        var problem = await _services.Links.CopyAsync(error);
        if(problem == null) {
            _services.Toasts.Show("Error copiado");
        }
        else {
            ShowProblem(problem);
        }
    }

    [RelayCommand]
    private void ContinueSetup() {
        SetupRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ReviewPending() {
        ReviewRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void DismissAction() {
        ActionMessage = null;
    }

    private async Task RefreshOnceAsync() {
        ShowSettings(_services.Settings.Read());
        var result = await _services.Channel.GetStatusAsync();
        if(result.Value is { } status) {
            ShowRunning(status);
        }
        else {
            await ShowNotRunningAsync(result.Error);
        }

        await ShowServiceDetailsAsync();
        Loaded = true;
    }

    private async Task ShowServiceDetailsAsync() {
        var state = await _services.Controller.GetStateAsync();
        SupervisorSummary = state.SupervisorProcessId is { } pid ? $"Corriendo (PID {pid.ToString(CultureInfo.InvariantCulture)})" : "No está corriendo";
        var now = _services.Time.GetUtcNow();
        if(_autostartCheckedAt is { } checkedAt && now - checkedAt < AutostartRefreshInterval) {
            return;
        }

        _autostartCheckedAt = now;
        var autostart = await _services.Controller.GetAutostartAsync();
        AutostartSummary = !autostart.Installed ? "Apagado (actívalo en Configuración)"
            : autostart.Paused ? "En pausa: vuelve cuando inicies el bot"
            : "Activado";
    }

    private async Task RunAsync(ServiceAction action) {
        Busy = true;
        ActionMessage = null;
        BusyText = action == ServiceAction.Stop ? "Deteniendo el bot…" : "Iniciando el bot…";
        try {
            var result = await _services.Controller.RunAsync(action);
            if(result.Succeeded) {
                _services.Toasts.Show(result.Message);
            }
            else {
                ShowProblem(result.Message);
            }
        } finally {
            Busy = false;
            BusyText = null;
        }

        _autostartCheckedAt = null;
        await RefreshAsync();
    }

    private void ShowProblem(string? problem) {
        ActionMessage = problem;
        ActionFailed = problem != null;
    }

    private void ShowRunning(BotStatusInfo status) {
        IsRunning = true;
        IsUnresponsive = false;
        StateKind = StatusKind.Ok;
        StateText = "Funcionando";
        Headline = "El bot está funcionando";
        Version = status.Version;
        Detail = $"{RelativeTime.Since(TimeSpan.FromSeconds(status.UptimeSeconds))} · v{status.Version}";
        ProcessSummary = $"{status.ProcessId.ToString(CultureInfo.InvariantCulture)} · desde {status.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm}";
        ShowTelegram(status.Telegram);
        ShowHerdr(status.Herdr);
        ShowController(status.Controller);
        PendingCount = status.PendingRequests;
        AdminPinConfigured = status.AdminPinConfigured;
        if(status.LastError is { } error) {
            LastError = error.Summary;
            LastErrorTitle = $"Último error · {RelativeTime.Ago(error.At, _services.Time.GetUtcNow())}";
        }
        else {
            LastError = null;
            LastErrorTitle = null;
        }
    }

    private void ShowTelegram(TelegramStatusInfo telegram) {
        (TelegramKind, Telegram) = telegram.Mode switch {
            TelegramModes.Polling when telegram.Connected == true => (StatusKind.Ok, "Conectado"),
            TelegramModes.Polling => (StatusKind.Warning, "Sin conexión"),
            TelegramModes.Webhook => (StatusKind.Ok, "Por webhook"),
            _ => (StatusKind.Neutral, "Apagado")
        };
        TelegramDetail = telegram.LastContactAt is { } last ? $"Último contacto {RelativeTime.Ago(last, _services.Time.GetUtcNow())}" : null;
    }

    private void ShowHerdr(HerdrStatusInfo herdr) {
        if(!herdr.Enabled) {
            (HerdrKind, Herdr, HerdrDetail) = (StatusKind.Neutral, "Apagado", "El bot no está mirando tus sesiones.");
            return;
        }

        if(herdr.Reachable != true) {
            (HerdrKind, Herdr, HerdrDetail) = (StatusKind.Error, "No responde", herdr.Error);
            return;
        }

        var sessions = herdr.Sessions ?? 0;
        HerdrKind = StatusKind.Ok;
        Herdr = sessions == 1 ? "1 sesión abierta" : $"{sessions} sesiones abiertas";
        HerdrDetail = null;
    }

    private void ShowController(ControllerStatusInfo controller) {
        (ControllerKind, Controller, ControllerDetail) = controller.State switch {
            ControllerStates.Open => (StatusKind.Ok, "Activo", $"«{controller.Name}» tiene su pestaña abierta."),
            ControllerStates.Missing => (StatusKind.Warning, "Sin pestaña", $"«{controller.Name}» todavía no tiene su pestaña en herdr."),
            ControllerStates.Unavailable => (StatusKind.Error, "No disponible", $"«{controller.Name}» no pudo abrirse. Revisa el log."),
            _ => (StatusKind.Neutral, "Apagado", "No tienes un asistente central.")
        };
    }

    private async Task ShowNotRunningAsync(LocalControlError? error) {
        IsRunning = false;
        var environment = _services.Environment.Reload();
        ShowPaths(environment);
        Version = ProcessSummary = string.Empty;
        LastError = LastErrorTitle = null;
        PendingCount = 0;
        if(error?.Code != ChannelErrorCodes.BotUnavailable) {
            ShowUnresponsive(error?.Message ?? "El bot contestó algo que no entiendo. Revisa el log o reinícialo.");
            return;
        }

        var state = await _services.Controller.GetStateAsync();
        if(state.Running) {
            ShowUnresponsive(state.ProcessId is { } pid
                ? $"Hay un bot corriendo (PID {pid}), pero no contesta por el canal local. Revisa el log o reinícialo."
                : "Hay un bot corriendo, pero no contesta por el canal local. Revisa el log o reinícialo.");
            return;
        }

        IsUnresponsive = false;
        StateKind = StatusKind.Neutral;
        StateText = "Detenido";
        Headline = "El bot está detenido";
        Detail = NeedsSetup
            ? "Termina la configuración y después inícialo."
            : environment.EndpointProblem ?? "Inícialo para ver el estado de Telegram y herdr.";
    }

    private void ShowUnresponsive(string detail) {
        IsUnresponsive = true;
        StateKind = StatusKind.Error;
        StateText = "No responde";
        Headline = "El bot no responde";
        Detail = detail;
    }

    private void ShowSettings(BotSettingsOverview settings) {
        NeedsSetup = !settings.IsComplete;
        MissingParts = settings.MissingParts;
        BotName = settings.BotUsername is { } bot ? $"@{bot}" : settings.HasBotToken ? "Configurado" : "Sin bot";
        Owners = settings.HasOwners ? string.Join(", ", settings.Owners) : "Sin dueño";
        Group = settings.GroupText;
        WorkspaceFolder = settings.WorkspaceFolder ?? "Sin carpeta";
    }

    private void ShowPaths(BotEnvironmentSnapshot environment) {
        ConfigPath = environment.Locations.UserConfigFile;
        LogPath = environment.Locations.LogFile;
        DataPath = environment.Locations.DataDirectory;
    }

    private static string Join(IReadOnlyList<string> parts) {
        return $"{string.Join(", ", parts.Take(parts.Count - 1))} y {parts[^1]}";
    }
}