using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class GroupCheck : ObservableObject {

    public GroupCheck(string text, ChecklistState state) {
        Text = text;
        State = state;
    }

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    public partial ChecklistState State { get; set; }

    [ObservableProperty]
    public partial string? Hint { get; set; }
}

public sealed partial class GroupStepViewModel : PairingStepViewModel {

    private const string _addedText = "Bot agregado a un grupo";

    private readonly ISetupProgressStore _progress;

    internal GroupStepViewModel(OnboardingViewModel flow, IBotChannel channel, AdminSessionStore session, ILinkLauncher links, IToastService toasts, ISetupProgressStore progress)
        : base(flow, channel, session, links, toasts) {
        _progress = progress;
        Added = new GroupCheck(_addedText, ChecklistState.Pending);
        Topics = new GroupCheck("Temas activados", ChecklistState.Pending);
        ManageTopics = new GroupCheck("Permiso para gestionar temas", ChecklistState.Pending);
        DeleteMessages = new GroupCheck("Permiso para eliminar mensajes", ChecklistState.Optional);
        Checks = [Added, Topics, ManageTopics, DeleteMessages];
    }

    public override OnboardingStep Kind => OnboardingStep.Group;

    public override string Title => "Conecta tu grupo con temas";

    public override string Description => "Cada sesión de Claude Code tendrá su propio tema dentro del grupo.";

    public override string PrimaryText => Flow.IsShortFlow ? "Listo" : "Continuar con tu espacio";

    public GroupCheck Added { get; }

    public GroupCheck Topics { get; }

    public GroupCheck ManageTopics { get; }

    public GroupCheck DeleteMessages { get; }

    public IReadOnlyList<GroupCheck> Checks { get; }

    public string Instructions => "Escanéalo con tu teléfono, elige o crea el grupo y deja que el bot sea administrador.";

    public string SettledText => Flow.LinkedGroupTitle is { Length: > 0 } title ? $"Tu grupo «{title}» ya está conectado" : "Tu grupo ya está conectado";

    [ObservableProperty]
    public partial string? DeleteHint { get; private set; }

    [ObservableProperty]
    public partial string? AlternativeProblem { get; private set; }

    protected override string PairingKind => PairingKinds.Group;

    protected override string WaitingText => "Esperando a que agregues el bot a un grupo…";

    protected override string? ProgressText(PairingInfo info) {
        return info.State is PairingStates.NeedsTopics or PairingStates.NeedsRights ? "Esperando a que lo cambies en Telegram…" : base.ProgressText(info);
    }

    protected override bool IsSettledByConfiguration() {
        OnPropertyChanged(nameof(SettledText));
        return !Flow.IsShortFlow && Flow.Progress.HasGroup;
    }

    protected override void OnStarting() {
        DeleteHint = null;
        SetText(Added, ChecklistState.Active, _addedText);
        Set(Topics, ChecklistState.Pending);
        Set(ManageTopics, ChecklistState.Pending);
        Set(DeleteMessages, ChecklistState.Optional);
    }

    protected override void OnShow(PairingInfo info) {
        var group = info.Group;
        var missing = group?.MissingRights ?? [];
        Added.Text = group?.Title is { Length: > 0 } title ? $"Bot agregado a «{title}»" : _addedText;
        switch(info.State) {
            case PairingStates.Waiting:
                Set(Added, ChecklistState.Active);
                Set(Topics, ChecklistState.Pending);
                Set(ManageTopics, ChecklistState.Pending);
                Set(DeleteMessages, ChecklistState.Optional);
                break;
            case PairingStates.NeedsTopics:
                Set(Added, ChecklistState.Done);
                Set(Topics, ChecklistState.Active, "Activa «Temas»: nombre del grupo → Editar → Temas. Lo reviso solo.");
                Set(ManageTopics, ChecklistState.Pending);
                Set(DeleteMessages, ChecklistState.Optional);
                break;
            case PairingStates.NeedsRights:
                Set(Added, ChecklistState.Done);
                Set(Topics, ChecklistState.Done);
                Set(ManageTopics, missing.Contains(TelegramAdminRights.ManageTopics) || group?.IsAdmin != true ? ChecklistState.Active : ChecklistState.Done,
                    "Hazlo administrador: nombre del grupo → Administradores → el bot → «Gestionar temas».");
                Set(DeleteMessages, missing.Contains(TelegramAdminRights.DeleteMessages) ? ChecklistState.Optional : ChecklistState.Done);
                break;
            case PairingStates.Done:
                Set(Added, ChecklistState.Done);
                Set(Topics, ChecklistState.Done);
                Set(ManageTopics, ChecklistState.Done);
                Set(DeleteMessages, missing.Contains(TelegramAdminRights.DeleteMessages) ? ChecklistState.Optional : ChecklistState.Done);
                DeleteHint = missing.Contains(TelegramAdminRights.DeleteMessages)
                    ? "Si además le das «Eliminar mensajes», el bot podrá borrar los temas de las sesiones cerradas."
                    : null;
                Flow.LinkedGroupTitle = group?.Title;
                SetDoneText(group?.Title is { Length: > 0 } done ? $"Grupo «{done}» listo" : "Grupo listo",
                    "Listo, con temas y permisos. Cada sesión que abras tendrá su propio tema.");
                break;
        }
    }

    [RelayCommand]
    private void UseManualSetup() {
        Flow.RequestManualSetup();
    }

    [RelayCommand]
    private async Task UsePrivateChatOnlyAsync() {
        var saved = _progress.UsePrivateChatOnly();
        if(!saved.Saved) {
            AlternativeProblem = saved.Problem;
            return;
        }

        AlternativeProblem = null;
        Flow.MarkConfigurationSaved(true);
        await Flow.StepFinishedAsync(OnboardingStep.Group);
    }

    protected override Task RunPrimaryAsync() {
        return Flow.StepFinishedAsync(OnboardingStep.Group);
    }

    private static void Set(GroupCheck check, ChecklistState state, string? hint = null) {
        check.State = state;
        check.Hint = state == ChecklistState.Active ? hint : null;
    }

    private static void SetText(GroupCheck check, ChecklistState state, string text) {
        check.Text = text;
        Set(check, state);
    }
}
