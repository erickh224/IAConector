using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Settings;

public sealed record SettingsServices(
    IBotSettingsReader Settings,
    IBotEnvironment Environment,
    IAppearanceService Appearance,
    IBotServiceController Controller,
    IFileLauncher Files,
    IToastService Toasts);

public sealed partial class SettingsViewModel : ObservableObject {

    public const string ChangePinCommand = "iaconector admin pin";

    public const string ResetPinCommand = "iaconector admin pin --reset";

    private readonly SettingsServices _services;
    private bool _loadingAppearance;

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
        Refresh();
    }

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
    public partial string AnthropicKey { get; private set; } = string.Empty;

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
        AnthropicKey = settings.HasAnthropicKey ? "Configurada" : "Sin llave";
        IsComplete = settings.IsComplete;
        ConfigPath = settings.ConfigPath;
        LogPath = environment.Locations.LogFile;
        DataPath = environment.Locations.DataDirectory;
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
            } else {
                Problem = result.Message;
            }
        } finally {
            Restarting = false;
        }
    }

    private bool CanRestartNow() => RestartPending && !Restarting;
}
