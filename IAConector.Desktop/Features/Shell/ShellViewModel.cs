using CommunityToolkit.Mvvm.ComponentModel;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Shell;

public sealed record ShellPage(string Title, string Subtitle, object Content);

public sealed partial class ShellViewModel : ObservableObject {

    private readonly IBotEnvironment _environment;

    public ShellViewModel(StatusViewModel status, SetupViewModel setup, PeopleViewModel people, IBotEnvironment environment) {
        _environment = environment;
        Status = status;
        Setup = setup;
        PeopleAdmin = people;
        StatusPage = new ShellPage("Estado", "Cómo está el bot", status);
        SetupPage = new ShellPage("Configuración", "Bot, grupo y carpeta", setup);
        PeoplePage = new ShellPage("Personas", "Quién tiene acceso (con PIN)", people);
        Pages = [StatusPage, SetupPage, PeoplePage];
        status.SetupRequested += (_, _) => SelectedPage = SetupPage;
        setup.ConfigurationSaved += (_, _) => UpdateTitle(_environment.Reload());
        UpdateTitle(environment.Current);
        SelectedPage = StatusPage;
    }

    public StatusViewModel Status { get; }

    public SetupViewModel Setup { get; }

    public PeopleViewModel PeopleAdmin { get; }

    public ShellPage StatusPage { get; }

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
        if(value == SetupPage) {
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