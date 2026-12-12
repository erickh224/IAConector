using CommunityToolkit.Mvvm.Input;

namespace IAConector.Desktop.Features.Setup;

public sealed partial class ManualSetupHostViewModel {

    private bool _saved;

    public ManualSetupHostViewModel(SetupViewModel setup) {
        Setup = setup;
        setup.ConfigurationSaved += (_, _) => _saved = true;
    }

    public event EventHandler<bool>? Closed;

    public SetupViewModel Setup { get; }

    public void Open() {
        _saved = false;
        Setup.Resume();
    }

    [RelayCommand]
    private void Close() {
        Closed?.Invoke(this, _saved);
    }
}
