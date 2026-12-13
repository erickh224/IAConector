using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed class OwnerStepViewModel : PairingStepViewModel {

    internal OwnerStepViewModel(OnboardingViewModel flow, IBotChannel channel, AdminSessionStore session, ILinkLauncher links, IToastService toasts)
        : base(flow, channel, session, links, toasts) {
    }

    public override OnboardingStep Kind => OnboardingStep.Owner;

    public override string Title => Flow.IsShortFlow ? "Agrega un dueño" : "Vincúlate como dueño";

    public override string Description => Flow.IsShortFlow
        ? "Quien escanee este código queda como dueño del bot: puede aprobar personas y usar todas las sesiones."
        : "Así el bot sabe que tú eres su dueño y solo te obedece a ti hasta que apruebes a alguien más.";

    public override string PrimaryText => Flow.IsShortFlow ? "Listo" : "Continuar con tu grupo";

    public string OwnersText => Flow.Progress.Owners.Count switch {
        0 => "Ya tienes un dueño vinculado",
        1 => $"Ya eres dueño: {Flow.Progress.Owners[0]}",
        _ => $"Ya hay dueños: {string.Join(", ", Flow.Progress.Owners)}"
    };

    protected override string PairingKind => PairingKinds.Owner;

    protected override string WaitingText => "Esperando a que toques «Iniciar» en Telegram…";

    protected override bool IsSettledByConfiguration() {
        OnPropertyChanged(nameof(OwnersText));
        return !Flow.IsShortFlow && Flow.Progress.HasOwners;
    }

    protected override void OnShow(PairingInfo info) {
        if(info.State == PairingStates.Done) {
            SetDoneText($"Listo, {Who(info.Owner)}: quedaste como dueño", "El bot ya te escribió en Telegram para confirmarlo.");
        }
    }

    protected override Task RunPrimaryAsync() {
        return Flow.StepFinishedAsync(OnboardingStep.Owner);
    }

    private static string Who(PairedOwnerInfo? owner) {
        if(owner == null) {
            return "dueño";
        }

        var name = string.IsNullOrWhiteSpace(owner.Name) ? owner.UserId : owner.Name;
        return owner.Username is { Length: > 0 } username ? $"{name} (@{username})" : name;
    }
}
