using CommunityToolkit.Mvvm.ComponentModel;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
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

    public ShellViewModel(StatusViewModel status, OnboardingViewModel onboarding, SetupViewModel setup, PeopleViewModel people, IBotEnvironment environment, DialogService dialogs, ToastService toasts) {
        _environment = environment;
        Dialogs = dialogs;
        Toasts = toasts;
        Status = status;
        Onboarding = onboarding;
        Setup = setup;
        PeopleAdmin = people;
        StatusPage = new ShellPage("Estado", "Icon.Home", status);
        OnboardingPage = new ShellPage("Configuración guiada", "Icon.QrCode", onboarding);
        SetupPage = new ShellPage("Configuración manual", "Icon.Settings", setup);
        PeoplePage = new ShellPage("Personas", "Icon.People", people);
        Pages = [StatusPage, OnboardingPage, SetupPage, PeoplePage];
        status.SetupRequested += (_, _) => SelectedPage = OnboardingPage;
        setup.ConfigurationSaved += (_, _) => UpdateTitle(_environment.Reload());
        onboarding.ConfigurationSaved += (_, _) => UpdateTitle(_environment.Reload());
        onboarding.ManualSetupRequested += (_, _) => SelectedPage = SetupPage;
        onboarding.Closed += (_, _) => SelectedPage = StatusPage;
        UpdateTitle(environment.Current);
        SelectedPage = StatusPage;
    }

    public DialogService Dialogs { get; }

    public ToastService Toasts { get; }

    public StatusViewModel Status { get; }

    public OnboardingViewModel Onboarding { get; }

    public SetupViewModel Setup { get; }

    public PeopleViewModel PeopleAdmin { get; }

    public ShellPage StatusPage { get; }

    public ShellPage OnboardingPage { get; }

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

    partial void OnSelectedPageChanged(ShellPage oldValue, ShellPage newValue) {
        if(oldValue == OnboardingPage && newValue != OnboardingPage) {
            _ = Onboarding.PauseAsync();
        }
    }

    partial void OnSelectedPageChanged(ShellPage value) {
        if(value == OnboardingPage) {
            _ = Onboarding.ResumeAsync();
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