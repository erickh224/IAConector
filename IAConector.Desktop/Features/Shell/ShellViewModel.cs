using CommunityToolkit.Mvvm.ComponentModel;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Pairing;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Shell;

public sealed class ShellPage : NavRailItem {

    public ShellPage(string title, string iconKey, object content) : base(title, iconKey) {
        Content = content;
    }

    public string Title => Label;

    public object Content { get; }
}

public sealed partial class ShellViewModel : ObservableObject {

    private readonly IBotEnvironment _environment;

    public ShellViewModel(StatusViewModel status, PairingViewModel pairing, SetupViewModel setup, PeopleViewModel people, IBotEnvironment environment, DialogService dialogs, ToastService toasts) {
        _environment = environment;
        Dialogs = dialogs;
        Toasts = toasts;
        Status = status;
        Pairing = pairing;
        Setup = setup;
        PeopleAdmin = people;
        StatusPage = new ShellPage("Estado", "Icon.Home", status);
        PairingPage = new ShellPage("Vincular con Telegram", "Icon.QrCode", pairing);
        SetupPage = new ShellPage("Configuración manual", "Icon.Settings", setup);
        PeoplePage = new ShellPage("Personas", "Icon.People", people);
        Pages = [StatusPage, PairingPage, SetupPage, PeoplePage];
        status.SetupRequested += (_, _) => SelectedPage = PairingPage;
        setup.ConfigurationSaved += (_, _) => UpdateTitle(_environment.Reload());
        pairing.ConfigurationSaved += (_, _) => UpdateTitle(_environment.Reload());
        UpdateTitle(environment.Current);
        SelectedPage = StatusPage;
    }

    public DialogService Dialogs { get; }

    public ToastService Toasts { get; }

    public StatusViewModel Status { get; }

    public PairingViewModel Pairing { get; }

    public SetupViewModel Setup { get; }

    public PeopleViewModel PeopleAdmin { get; }

    public ShellPage StatusPage { get; }

    public ShellPage PairingPage { get; }

    public ShellPage SetupPage { get; }

    public ShellPage PeoplePage { get; }

    public IReadOnlyList<ShellPage> Pages { get; }

    public string Version { get; } = $"IAConector Desktop {AppVersion.Current}";

    [ObservableProperty]
    public partial string Title { get; private set; } = "IAConector";

    [ObservableProperty]
    public partial ShellPage SelectedPage { get; set; }

    public Task StartAsync() {
        return Status.RefreshAsync();
    }

    partial void OnSelectedPageChanged(ShellPage value) {
        if(value == PairingPage) {
            Pairing.Activate();
        } else if(value == SetupPage) {
            Setup.Resume();
        } else if(value == PeoplePage) {
            _ = PeopleAdmin.ActivateAsync();
        } else if(value == StatusPage) {
            _ = Status.RefreshAsync();
        }
    }

    private void UpdateTitle(BotEnvironmentSnapshot environment) {
        Title = environment.AssistantName is { } name ? $"IAConector · {name}" : "IAConector";
    }
}