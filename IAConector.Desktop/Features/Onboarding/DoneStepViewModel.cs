using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed record SummaryRow(string Label, string Value, bool IsMono, OnboardingStep Step, ICommand Change) {
    public string ChangeName => $"Cambiar {Label.ToLowerInvariant()}";
}

public enum DoneState {
    Review,
    Saving,
    Restarting,
    Saved,
    SaveFailed,
    RestartFailed
}

public sealed partial class DoneStepViewModel : OnboardingStepViewModel {

    private readonly ISetupProgressStore _progress;
    private readonly IBotServiceController _controller;

    internal DoneStepViewModel(OnboardingViewModel flow, ISetupProgressStore progress, IBotServiceController controller) : base(flow) {
        _progress = progress;
        _controller = controller;
    }

    public override OnboardingStep Kind => OnboardingStep.Done;

    public override string Title => State switch {
        DoneState.Saved => "Tu asistente está conectado",
        DoneState.RestartFailed => "Falta reiniciar el bot",
        _ => "Todo listo"
    };

    public override string Description => State switch {
        DoneState.Saved => "Escríbele en tu grupo: cada sesión tendrá su propio tema.",
        DoneState.RestartFailed => "Tu configuración quedó guardada. El bot la toma cuando se reinicia.",
        _ => "Revisa que todo esté bien. Al guardar, el bot se reinicia para tomar los cambios."
    };

    public override string PrimaryText => IsSaved || State == DoneState.RestartFailed ? "Ir al panel" : "Guardar y reiniciar el bot";

    public override bool AllowsBack => !IsSaved && State != DoneState.RestartFailed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSaved), nameof(IsReviewing), nameof(ProgressText), nameof(IsSaveFailed), nameof(IsRestartFailed))]
    public partial DoneState State { get; private set; }

    public bool IsSaved => State == DoneState.Saved;

    public bool IsSaveFailed => State == DoneState.SaveFailed;

    public bool IsRestartFailed => State == DoneState.RestartFailed;

    public bool IsReviewing => State is DoneState.Review or DoneState.Saving or DoneState.Restarting or DoneState.SaveFailed;

    public string? ProgressText => State switch {
        DoneState.Saving => "Guardando la configuración…",
        DoneState.Restarting => "Reiniciando el bot…",
        _ => null
    };

    [ObservableProperty]
    public partial IReadOnlyList<SummaryRow> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public void Reset() {
        State = DoneState.Review;
        Problem = null;
    }

    public override Task EnterAsync() {
        if(State != DoneState.Saved && State != DoneState.RestartFailed) {
            State = DoneState.Review;
            Problem = null;
        }

        Flow.Workspace.EnsureLoaded();
        Rows = BuildRows();
        RefreshChrome();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task ChangeAsync(OnboardingStep step) {
        return Flow.GoToAsync(step);
    }

    [RelayCommand]
    private Task RetryRestartAsync() {
        return RestartAsync();
    }

    protected override async Task RunPrimaryAsync() {
        if(IsSaved || State == DoneState.RestartFailed) {
            await Flow.StepFinishedAsync(OnboardingStep.Done);
            return;
        }

        IsBusy = true;
        Problem = null;
        State = DoneState.Saving;
        RefreshChrome();
        try {
            var saved = _progress.SaveWorkspace(Flow.Workspace.Form);
            if(!saved.Saved) {
                State = DoneState.SaveFailed;
                Problem = saved.Problem;
                return;
            }

            Flow.Workspace.ClearSecrets();
            Flow.MarkConfigurationSaved(true);
            Rows = BuildRows();
        } finally {
            IsBusy = false;
            RefreshChrome();
        }

        await RestartAsync();
    }

    private async Task RestartAsync() {
        IsBusy = true;
        State = DoneState.Restarting;
        Problem = null;
        RefreshChrome();
        try {
            var restarted = await _controller.RunAsync(ServiceAction.Restart);
            State = restarted.Succeeded ? DoneState.Saved : DoneState.RestartFailed;
            if(restarted.Succeeded) {
                Flow.MarkRestarted();
            }

            Problem = restarted.Succeeded ? null : restarted.Message;
        } finally {
            IsBusy = false;
            RefreshChrome();
        }
    }

    private IReadOnlyList<SummaryRow> BuildRows() {
        var progress = Flow.Progress;
        var workspace = Flow.Workspace;
        var bot = Flow.Bot.ValidatedUsername ?? progress.BotUsername;
        var group = progress.HasGroup
            ? Flow.LinkedGroupTitle is { Length: > 0 } title ? $"«{title}»" : "Grupo con temas vinculado"
            : progress.PrivateChatOnly ? "Solo el chat privado" : "Sin grupo";
        return [
            new SummaryRow("Bot", bot is { Length: > 0 } ? $"@{bot}" : "Bot guardado", false, OnboardingStep.Bot, ChangeCommand),
            new SummaryRow("Dueño", progress.HasOwners ? string.Join(", ", progress.Owners) : "Sin dueño", false, OnboardingStep.Owner, ChangeCommand),
            new SummaryRow("Grupo", group, false, OnboardingStep.Group, ChangeCommand),
            new SummaryRow("Carpeta", workspace.Folder, true, OnboardingStep.Workspace, ChangeCommand),
            new SummaryRow("Asistente", workspace.AssistantSummary, false, OnboardingStep.Workspace, ChangeCommand),
            new SummaryRow("Avanzado", workspace.AdvancedSummary, false, OnboardingStep.Workspace, ChangeCommand)
        ];
    }
}
