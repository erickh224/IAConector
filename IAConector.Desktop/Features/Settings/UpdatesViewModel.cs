using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Desktop.Features.Settings;

public enum UpdateState {
    NotInstalled,
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Applying,
    Failed
}

public sealed partial class UpdatesViewModel : ObservableObject {

    private readonly IUpdateCoordinator _updates;
    private readonly IToastService _toasts;

    public UpdatesViewModel(IUpdateCoordinator updates, IToastService toasts, IReadOnlyList<string> foldersAtRisk) {
        _updates = updates;
        _toasts = toasts;
        var installation = updates.Installation;
        InstalledVersion = installation.IsInstalled ? installation.Version : $"{installation.Version} (sin instalador)";
        FeedPath = updates.FeedPath;
        InstallRoot = installation.RootDirectory;
        DataAtRisk = foldersAtRisk.Count == 0 ? null
            : $"El programa quedó instalado en una carpeta que contiene tus datos ({string.Join(", ", foldersAtRisk)}). Desinstalarlo los borraría: reinstálalo en la carpeta por defecto.";
        State = installation.IsInstalled ? UpdateState.Idle : UpdateState.NotInstalled;
    }

    public string InstalledVersion { get; }

    public string FeedPath { get; }

    public string? InstallRoot { get; }

    public bool HasInstallRoot => InstallRoot != null;

    public string? DataAtRisk { get; }

    public bool IsInstalled => State != UpdateState.NotInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsBusy), nameof(ShowsApply), nameof(ShowsProgress), nameof(IsInstalled), nameof(ShowsNotInstalled))]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand), nameof(ApplyCommand))]
    public partial UpdateState State { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial AvailableUpdate? Available { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial int Progress { get; private set; }

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public bool IsBusy => State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Applying;

    public bool ShowsApply => State == UpdateState.Available;

    public bool ShowsProgress => State == UpdateState.Downloading;

    public bool ShowsNotInstalled => State == UpdateState.NotInstalled;

    public string ApplyNote => "El bot se detiene unos segundos y vuelve a arrancar como estaba; la app se reinicia sola.";

    public string NotInstalledNote => "Esta copia no se instaló con el instalador de Windows, así que no se actualiza sola. Arma el instalador con scripts\\package\\package-windows.ps1.";

    public string StatusText => State switch {
        UpdateState.NotInstalled => "Sin instalador",
        UpdateState.Checking => "Buscando actualizaciones…",
        UpdateState.UpToDate => "Tienes la última versión.",
        UpdateState.Available => $"Hay una versión nueva: {Available?.Version}.",
        UpdateState.Downloading => $"Descargando la versión {Available?.Version}… {Progress} %",
        UpdateState.Applying => "Deteniendo el bot y aplicando la actualización…",
        UpdateState.Failed => "No pude terminar.",
        _ => "Busca si hay una versión nueva en la carpeta de actualizaciones."
    };

    public Task Operation { get; private set; } = Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckAsync() {
        Operation = RunCheckAsync();
        return Operation;
    }

    private bool CanCheck() => IsInstalled && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() {
        Operation = RunApplyAsync(Available!);
        return Operation;
    }

    private bool CanApply() => State == UpdateState.Available && Available != null;

    private async Task RunCheckAsync() {
        Problem = null;
        State = UpdateState.Checking;
        try {
            Available = await _updates.CheckAsync();
            State = Available == null ? UpdateState.UpToDate : UpdateState.Available;
        } catch(UpdateFeedMissingException ex) {
            Fail($"{ex.Message} Créala y copia ahí lo que deja el script del instalador, o cambia {UpdateFeed.SourceKey} en tu config.json.");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or System.Text.Json.JsonException) {
            Fail($"No pude revisar la carpeta de actualizaciones: {ex.Message}");
        }
    }

    private async Task RunApplyAsync(AvailableUpdate update) {
        Problem = null;
        Progress = 0;
        State = UpdateState.Downloading;
        try {
            var result = await _updates.UpdateAsync(update, percent => {
                Progress = Math.Clamp(percent, 0, 100);
                if(percent >= 100) {
                    State = UpdateState.Applying;
                }
            });
            if(!result.Succeeded) {
                Fail(result.Message);
                return;
            }

            State = UpdateState.Applying;
            _toasts.Show(result.Message);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException) {
            Fail($"No pude descargar la actualización: {ex.Message}");
        }
    }

    private void Fail(string message) {
        Problem = message;
        State = UpdateState.Failed;
    }
}