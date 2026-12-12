using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Features.Pin;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class ProtectStepViewModel : OnboardingStepViewModel {

    internal ProtectStepViewModel(OnboardingViewModel flow) : base(flow) {
        flow.Pin.CreateCommand.CanExecuteChanged += (_, _) => PrimaryCommand.NotifyCanExecuteChanged();
    }

    public override OnboardingStep Kind => OnboardingStep.Protect;

    public override string Title => "Protege la administración";

    public override string Description => "Opcional. Con un PIN, nadie que use este PC puede cambiar quién tiene acceso a tu bot sin saberlo.";

    public override string PrimaryText => "Crear el PIN";

    public override string SecondaryText => "Omitir por ahora";

    public override ICommand SecondaryCommand => SkipCommand;

    public PinViewModel Pin => Flow.Pin;

    public string PinRule => PinViewModel.PinRule;

    public bool WasShown { get; private set; }

    public bool Created { get; private set; }

    public async Task<bool> IsNeededAsync() {
        await Pin.LoadAsync();
        WasShown = Pin.IsReady && Pin.IsCreating;
        return WasShown;
    }

    public override async Task OnPinUnlockedAsync() {
        Created = true;
        await Flow.StepFinishedAsync(OnboardingStep.Protect);
    }

    protected override bool CanRunPrimary() {
        return !IsBusy && Pin.CreateCommand.CanExecute(null);
    }

    protected override Task RunPrimaryAsync() {
        return Pin.CreateCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private Task SkipAsync() {
        Created = false;
        return Flow.StepFinishedAsync(OnboardingStep.Protect);
    }
}
