using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Features.Pairing;
using IAConector.Desktop.Features.Setup;

namespace IAConector.Desktop.Features.Shell;

public sealed partial class InterimOnboardingViewModel : ObservableObject, IOnboardingFlow {

    private bool _saved;

    public InterimOnboardingViewModel(PairingViewModel pairing, SetupViewModel setup) {
        Pairing = pairing;
        Setup = setup;
        pairing.ConfigurationSaved += (_, _) => _saved = true;
        setup.ConfigurationSaved += (_, _) => _saved = true;
        Content = pairing;
    }

    public event EventHandler<OnboardingClosedEventArgs>? Closed;

    public PairingViewModel Pairing { get; }

    public SetupViewModel Setup { get; }

    [ObservableProperty]
    public partial object Content { get; private set; }

    [ObservableProperty]
    public partial OnboardingRequest Request { get; private set; } = OnboardingRequest.Resume;

    public void Open(OnboardingRequest request) {
        Request = request;
        _saved = false;
        if(request.Section is OnboardingSection.ManualSetup or OnboardingSection.Workspace or OnboardingSection.Claude) {
            Setup.Resume();
            Content = Setup;
            return;
        }

        Pairing.Activate();
        Content = Pairing;
    }

    [RelayCommand]
    private void Exit() {
        Closed?.Invoke(this, new OnboardingClosedEventArgs(_saved));
    }
}
