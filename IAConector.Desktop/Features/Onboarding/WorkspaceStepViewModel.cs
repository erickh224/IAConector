using CommunityToolkit.Mvvm.ComponentModel;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class WorkspaceStepViewModel : OnboardingStepViewModel {

    public const string FolderHelp = "El bot solo ve y abre sesiones dentro de esta carpeta y sus subcarpetas.";

    public const string MissingFolderProblem = "No encuentro esa carpeta. Escribe una que exista o elígela con «Elegir carpeta…».";

    private readonly IUserSetupService _setup;
    private readonly ISetupProgressStore _progress;
    private bool _loaded;

    internal WorkspaceStepViewModel(OnboardingViewModel flow, IUserSetupService setup, ISetupProgressStore progress) : base(flow) {
        _setup = setup;
        _progress = progress;
    }

    public override OnboardingStep Kind => OnboardingStep.Workspace;

    public override string Title => "Elige dónde trabaja el bot";

    public override string Description => "Las sesiones de Claude Code que el bot abre y lee viven en tu carpeta de trabajo.";

    public override string PrimaryText => Flow.IsShortFlow ? "Guardar" : "Revisar y terminar";

    internal Func<string, bool> FolderExists { get; set; } = path => Directory.Exists(UserConfigSetupInput.ExpandHome(path.Trim().Trim('"')));

    [ObservableProperty]
    public partial string Folder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial FieldValidation FolderValidation { get; private set; }

    [ObservableProperty]
    public partial string FolderMessage { get; private set; } = FolderHelp;

    [ObservableProperty]
    public partial bool HasAssistant { get; set; } = true;

    [ObservableProperty]
    public partial string AssistantName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? AssistantProblem { get; private set; }

    [ObservableProperty]
    public partial string WritableSessions { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WritableHint { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AnthropicKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AnthropicHint { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowAdvanced { get; set; }

    [ObservableProperty]
    public partial string? SaveProblem { get; private set; }

    public WorkspaceForm Form => new(Folder, HasAssistant ? AssistantName : null, WritableSessions, AnthropicKey);

    public string AssistantSummary => HasAssistant ? $"«{AssistantName.Trim()}»" : "Sin asistente central";

    public string AdvancedSummary {
        get {
            var writable = WritableSessions.Trim() switch {
                "" => Flow.Progress.WritableSessions is { } saved ? UserConfigSetupInput.DescribeWritableSessions(saved) : "ninguna",
                UserConfigSetupInput.AllWord => "todas",
                UserConfigSetupInput.NoneWord => "ninguna",
                var names => names
            };
            var key = AnthropicKey.Trim().Length > 0 ? "llave nueva" : Flow.Progress.HasAnthropicKey ? "llave guardada" : "sin llave";
            return $"Escritura: {writable} · Anthropic: {key}";
        }
    }

    public void Reset() {
        _loaded = false;
        AnthropicKey = string.Empty;
        SaveProblem = null;
    }

    public void ClearSecrets() {
        AnthropicKey = string.Empty;
    }

    public void EnsureLoaded() {
        if(!_loaded) {
            Load();
        }
    }

    public override Task EnterAsync() {
        SaveProblem = null;
        EnsureLoaded();

        RefreshChrome();
        return Task.CompletedTask;
    }

    public bool Validate() {
        var folderOk = !string.IsNullOrWhiteSpace(Folder) && FolderExists(Folder);
        FolderValidation = folderOk ? FieldValidation.Valid : FieldValidation.Invalid;
        FolderMessage = folderOk ? FolderHelp : MissingFolderProblem;
        AssistantProblem = HasAssistant && !HerdrControllerOptions.IsValidName(AssistantName) ? UserConfigSetupInput.InvalidAssistantNameMessage : null;
        return folderOk && AssistantProblem == null;
    }

    partial void OnFolderChanged(string value) {
        if(!_loaded) {
            return;
        }

        var exists = !string.IsNullOrWhiteSpace(value) && FolderExists(value);
        FolderValidation = exists ? FieldValidation.Valid : FieldValidation.Invalid;
        FolderMessage = exists ? FolderHelp : MissingFolderProblem;
    }

    partial void OnAssistantNameChanged(string value) {
        if(AssistantProblem != null) {
            AssistantProblem = HasAssistant && !HerdrControllerOptions.IsValidName(value) ? UserConfigSetupInput.InvalidAssistantNameMessage : null;
        }
    }

    partial void OnHasAssistantChanged(bool value) {
        if(!value) {
            AssistantProblem = null;
        }
    }

    protected override async Task RunPrimaryAsync() {
        if(!Validate()) {
            return;
        }

        if(!Flow.IsShortFlow) {
            await Flow.StepFinishedAsync(OnboardingStep.Workspace);
            return;
        }

        IsBusy = true;
        try {
            var saved = _progress.SaveWorkspace(Form);
            if(!saved.Saved) {
                SaveProblem = saved.Problem;
                return;
            }

            ClearSecrets();
            Flow.MarkConfigurationSaved(true);
            await Flow.StepFinishedAsync(OnboardingStep.Workspace);
        } finally {
            IsBusy = false;
        }
    }

    private void Load() {
        var snapshot = _setup.Load();
        var progress = Flow.Progress;
        Folder = snapshot.SuggestedFolder;
        HasAssistant = !(progress.HasWorkspace && progress.AssistantName == null);
        AssistantName = progress.AssistantName ?? snapshot.SuggestedAssistantName;
        WritableSessions = string.Empty;
        WritableHint = snapshot.SavedWritableSessions is { } saved
            ? $"Vacío: mantener las de ahora ({UserConfigSetupInput.DescribeWritableSessions(saved)}). Escribe «-» para ninguna, «*» para todas o los nombres de pestaña separados por coma."
            : "Vacío: ninguna por ahora. Escribe «*» para todas o los nombres de pestaña separados por coma.";
        AnthropicKey = string.Empty;
        AnthropicHint = snapshot.HasAnthropicKey
            ? "Vacío: mantener la llave guardada. Sirve para conversar con Claude en el chat sin abrir una sesión de herdr."
            : "Vacío: sin llave por ahora. Sirve para conversar con Claude en el chat sin abrir una sesión de herdr.";
        AssistantProblem = null;
        FolderValidation = FieldValidation.None;
        FolderMessage = FolderHelp;
        _loaded = true;
    }
}
