using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Desktop.Features.Settings;

public sealed record SettingsServices(
    IBotSettingsReader Settings,
    IBotEnvironment Environment,
    IAppearanceService Appearance,
    IBotServiceController Controller,
    IFileLauncher Files,
    IToastService Toasts,
    IUpdateCoordinator Updates);

public sealed partial class SettingsViewModel : ObservableObject {

    public const string ChangePinCommand = "iaconector admin pin";
    public const string ResetPinCommand = "iaconector admin pin --reset";
    public const string AutostartLabel = "Encender solo y volver a levantarlo si se cae";
    private readonly SettingsServices _services;
    private bool _loadingAppearance;
    private bool _loadingAutostart;
    private Task? _autostartRefresh;

    public SettingsViewModel(SettingsServices services) {
        _services = services;
        Themes = [
            new SegmentedFilterItem("Sistema", ThemePreference.System),
            new SegmentedFilterItem("Claro", ThemePreference.Light),
            new SegmentedFilterItem("Oscuro", ThemePreference.Dark)
        ];
        _loadingAppearance = true;
        SelectedTheme = Themes.Single(t => Equals(t.Value, services.Appearance.Theme));
        ReduceMotion = services.Appearance.ReduceMotion;
        _loadingAppearance = false;
        var root = services.Updates.Installation.RootDirectory;
        Updates = new UpdatesViewModel(services.Updates, services.Toasts, root == null ? [] : InstallLayout.FoldersAtRisk(root, services.Environment.Current.Locations));
        Refresh();
    }

    public UpdatesViewModel Updates { get; }

    public event EventHandler<OnboardingRequest>? OnboardingRequested;

    public IReadOnlyList<SegmentedFilterItem> Themes { get; }

    [ObservableProperty]
    public partial SegmentedFilterItem SelectedTheme { get; set; }

    [ObservableProperty]
    public partial bool ReduceMotion { get; set; }

    [ObservableProperty]
    public partial string Bot { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Owners { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Group { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Folder { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string WritableSessions { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Assistant { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OwnerAction))]
    public partial bool HasOwners { get; private set; }

    public string OwnerAction => HasOwners ? "Agregar dueño" : "Vincular dueño";

    [ObservableProperty]
    public partial bool IsComplete { get; private set; }

    [ObservableProperty]
    public partial string ConfigPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LogPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DataPath { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestartNowCommand))]
    public partial bool RestartPending { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestartNowCommand))]
    public partial bool Restarting { get; private set; }

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public string Version { get; } = AppVersion.Current;

    public string ThemeNote => "Se guarda solo en este PC y no cambia nada del bot.";

    public string ReduceMotionNote => "Los pasos del asistente cambian al instante, sin animación.";

    public string AutostartExplanation { get; } = ExplainAutostart(UserConfigFile.CurrentPlatform);

    public string AutostartPausedNote { get; } = PausedNote(UserConfigFile.CurrentPlatform);

    [ObservableProperty]
    public partial bool AutostartOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutostartStateText), nameof(CanToggleAutostart))]
    public partial bool AutostartLoaded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutostartStateText))]
    public partial bool AutostartPaused { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAutostartOutdated))]
    public partial bool AutostartOutdated { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutostartStateText), nameof(CanToggleAutostart))]
    [NotifyCanExecuteChangedFor(nameof(UpdateAutostartCommand))]
    public partial bool AutostartBusy { get; private set; }

    [ObservableProperty]
    public partial string? AutostartProblem { get; private set; }

    public bool CanToggleAutostart => AutostartLoaded && !AutostartBusy;

    public bool ShowsAutostartPaused => AutostartOn && AutostartPaused;

    public bool ShowsAutostartOutdated => AutostartOn && AutostartOutdated;

    public string AutostartStateText => !AutostartLoaded ? "Revisando…"
        : AutostartBusy ? AutostartOn ? "Activando…" : "Apagando…"
        : !AutostartOn ? "Apagado"
        : AutostartPaused ? "En pausa"
        : "Activado";

    public Task AutostartUpdate { get; private set; } = Task.CompletedTask;

    public static string ExplainAutostart(UserConfigPlatform platform) {
        return platform switch {
            UserConfigPlatform.Windows => "Con el Programador de tareas de Windows: lo enciende al iniciar sesión y, si se cae, lo vuelve a levantar en segundos.",
            UserConfigPlatform.MacOS => "Con launchd de macOS: lo enciende al iniciar sesión y lo vuelve a levantar si se cae.",
            _ => "Con systemd de tu usuario: lo enciende al iniciar sesión y lo vuelve a levantar si se cae."
        };
    }

    public static string PausedNote(UserConfigPlatform platform) {
        return platform == UserConfigPlatform.Windows
            ? "Detuviste el bot: vuelve cuando lo inicies desde Inicio."
            : "El bot está detenido: vuelve cuando lo inicies desde Inicio o al iniciar sesión otra vez.";
    }

    public Task RefreshAutostartAsync() {
        if(_autostartRefresh is { IsCompleted: false } running) {
            return running;
        }

        _autostartRefresh = LoadAutostartAsync();
        return _autostartRefresh;
    }

    public void Refresh() {
        var settings = _services.Settings.Read();
        var environment = _services.Environment.Current;
        Bot = settings.BotUsername is { } bot ? $"@{bot}" : settings.HasBotToken ? "Configurado" : "Sin bot";
        Owners = settings.HasOwners ? string.Join(", ", settings.Owners) : "Nadie vinculado como dueño";
        HasOwners = settings.HasOwners;
        Group = settings.GroupText;
        Folder = settings.WorkspaceFolder ?? "Sin carpeta";
        WritableSessions = settings.WritableSessions switch {
            null => "Ninguna",
            { All: true } => "Todas",
            { Names.Count: 0 } => "Ninguna",
            { Names: var names } => string.Join(", ", names)
        };
        Assistant = settings.AssistantName is { } name ? $"«{name}»" : "Sin asistente central";
        IsComplete = settings.IsComplete;
        ConfigPath = settings.ConfigPath;
        LogPath = environment.Locations.LogFile;
        DataPath = environment.Locations.DataDirectory;
        _ = RefreshAutostartAsync();
    }

    public void MarkRestartRequired() {
        RestartPending = true;
    }

    partial void OnSelectedThemeChanged(SegmentedFilterItem value) {
        if(value is null) {
            _loadingAppearance = true;
            SelectedTheme = Themes.Single(t => Equals(t.Value, _services.Appearance.Theme));
            _loadingAppearance = false;
            return;
        }

        if(!_loadingAppearance && value.Value is ThemePreference preference) {
            _services.Appearance.ApplyTheme(preference);
        }
    }

    partial void OnReduceMotionChanged(bool value) {
        if(!_loadingAppearance) {
            _services.Appearance.ApplyReduceMotion(value);
        }
    }

    partial void OnAutostartOnChanged(bool value) {
        OnPropertyChanged(nameof(AutostartStateText));
        OnPropertyChanged(nameof(ShowsAutostartPaused));
        OnPropertyChanged(nameof(ShowsAutostartOutdated));
        if(!_loadingAutostart) {
            AutostartUpdate = ApplyAutostartAsync(value);
        }
    }

    partial void OnAutostartPausedChanged(bool value) {
        OnPropertyChanged(nameof(ShowsAutostartPaused));
    }

    [RelayCommand(CanExecute = nameof(CanUpdateAutostart))]
    private Task UpdateAutostartAsync() {
        AutostartUpdate = ApplyAutostartAsync(true);
        return AutostartUpdate;
    }

    private bool CanUpdateAutostart() => !AutostartBusy;

    private async Task LoadAutostartAsync() {
        ShowAutostart(await _services.Controller.GetAutostartAsync());
    }

    private async Task ApplyAutostartAsync(bool enabled) {
        AutostartBusy = true;
        AutostartProblem = null;
        try {
            var result = await _services.Controller.SetAutostartAsync(enabled);
            if(result.Succeeded) {
                _services.Toasts.Show(result.Message);
            }
            else {
                AutostartProblem = result.Message;
            }

            ShowAutostart(await _services.Controller.GetAutostartAsync());
        } finally {
            AutostartBusy = false;
        }
    }

    private void ShowAutostart(AutostartStatus status) {
        _loadingAutostart = true;
        AutostartOn = status.Installed;
        _loadingAutostart = false;
        AutostartPaused = status.Paused;
        AutostartOutdated = status.Outdated;
        AutostartLoaded = true;
    }

    [RelayCommand]
    private void Change(OnboardingSection section) {
        OnboardingRequested?.Invoke(this, new OnboardingRequest(section));
    }

    [RelayCommand]
    private void ContinueOnboarding() {
        OnboardingRequested?.Invoke(this, OnboardingRequest.Resume);
    }

    [RelayCommand]
    private void RepeatOnboarding() {
        OnboardingRequested?.Invoke(this, OnboardingRequest.Again);
    }

    [RelayCommand]
    private void OpenFolder(string? path) {
        if(string.IsNullOrWhiteSpace(path)) {
            return;
        }

        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path;
        Problem = _services.Files.Open(folder);
    }

    [RelayCommand(CanExecute = nameof(CanRestartNow))]
    private async Task RestartNowAsync() {
        Restarting = true;
        try {
            var result = await _services.Controller.RunAsync(ServiceAction.Restart);
            if(result.Succeeded) {
                RestartPending = false;
                Problem = null;
                _services.Toasts.Show(result.Message);
            }
            else {
                Problem = result.Message;
            }
        } finally {
            Restarting = false;
        }
    }

    private bool CanRestartNow() => RestartPending && !Restarting;
}