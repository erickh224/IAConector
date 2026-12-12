using System.ComponentModel;
using System.Globalization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Settings;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Shell;

public enum ShellLayout {
    Compact,
    Medium,
    Wide
}

public sealed class ShellPage : NavRailItem {

    public ShellPage(string title, string iconKey, object content) : base(title, iconKey) {
        Content = content;
    }

    public string Title => Label;

    public object Content { get; }
}

public sealed record ShellServices(
    IOnboardingFlow Onboarding,
    ManualSetupHostViewModel ManualSetup,
    IBotEnvironment Environment,
    IBotSettingsReader Settings,
    DialogService Dialogs,
    ToastService Toasts);

public sealed partial class ShellViewModel : ObservableObject {

    public static readonly Size MinimumSize = new(640, 480);

    private const double _workAreaShare = 0.9;

    private readonly ShellServices _services;
    private ShellPage _pageBeforeOnboarding;
    private bool _started;
    private bool _manualSetupFromWizard;
    private bool _manualSetupSaved;

    public ShellViewModel(StatusViewModel status, PeopleViewModel people, SettingsViewModel settings, ShellServices services) {
        _services = services;
        Status = status;
        PeopleAdmin = people;
        Settings = settings;
        Onboarding = services.Onboarding;
        ManualSetup = services.ManualSetup;
        Overlay = Onboarding;
        HomePage = new ShellPage("Inicio", "Icon.Home", status);
        PeoplePage = new ShellPage("Personas", "Icon.People", people);
        SettingsPage = new ShellPage("Configuración", "Icon.Settings", settings);
        Pages = [HomePage, PeoplePage, SettingsPage];
        status.SetupRequested += (_, _) => OpenOnboarding(OnboardingRequest.Resume);
        status.ReviewRequested += (_, _) => ReviewPending();
        status.PropertyChanged += OnPendingChanged;
        people.PropertyChanged += OnPendingChanged;
        settings.OnboardingRequested += (_, request) => OpenOnboarding(request);
        Onboarding.Closed += (_, e) => CloseOnboarding(e.RestartRequired || (_manualSetupSaved && e.Outcome != OnboardingOutcome.Completed));
        Onboarding.ManualSetupRequested += (_, _) => OpenManualSetup(true);
        ManualSetup.Closed += (_, saved) => CloseManualSetup(saved);
        UpdateTitle(services.Environment.Current);
        SelectedPage = HomePage;
        _pageBeforeOnboarding = HomePage;
    }

    public DialogService Dialogs => _services.Dialogs;

    public ToastService Toasts => _services.Toasts;

    public StatusViewModel Status { get; }

    public PeopleViewModel PeopleAdmin { get; }

    public SettingsViewModel Settings { get; }

    public IOnboardingFlow Onboarding { get; }

    public ManualSetupHostViewModel ManualSetup { get; }

    [ObservableProperty]
    public partial object Overlay { get; private set; }

    public ShellPage HomePage { get; }

    public ShellPage PeoplePage { get; }

    public ShellPage SettingsPage { get; }

    public IReadOnlyList<ShellPage> Pages { get; }

    public string Version { get; } = $"IAConector Desktop {AppVersion.Current}";

    [ObservableProperty]
    public partial string Title { get; private set; } = "IAConector";

    [ObservableProperty]
    public partial ShellPage SelectedPage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboard))]
    public partial bool IsOnboarding { get; private set; }

    public bool IsDashboard => !IsOnboarding;

    [ObservableProperty]
    public partial ShellLayout Layout { get; private set; } = ShellLayout.Wide;

    public static ShellLayout LayoutFor(double width) {
        return width < WizardFrame.CompactWidth ? ShellLayout.Compact : width < WizardFrame.WideWidth ? ShellLayout.Medium : ShellLayout.Wide;
    }

    public static Size FitToWorkArea(Size requested, Size workArea) {
        var width = Math.Min(requested.Width, Math.Floor(workArea.Width * _workAreaShare));
        var height = Math.Min(requested.Height, Math.Floor(workArea.Height * _workAreaShare));
        return new Size(Math.Max(MinimumSize.Width, width), Math.Max(MinimumSize.Height, height));
    }

    public void UpdateLayout(double width) {
        Layout = LayoutFor(width);
    }

    public Task StartAsync() {
        _started = true;
        if(!_services.Settings.Read().IsComplete) {
            OpenOnboarding(OnboardingRequest.Resume);
        }

        var refresh = Status.RefreshAsync();
        if(SelectedPage != HomePage) {
            Activate(SelectedPage);
        }

        return refresh;
    }

    public void OpenOnboarding(OnboardingRequest request) {
        if(!IsOnboarding) {
            _pageBeforeOnboarding = SelectedPage;
        }

        if(request.Section == OnboardingSection.ManualSetup) {
            OpenManualSetup(false);
            return;
        }

        _manualSetupSaved = false;
        Overlay = Onboarding;
        Onboarding.Open(request);
        IsOnboarding = true;
    }

    [RelayCommand]
    private void GoTo(string? index) {
        if(IsOnboarding || !int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out var position) || position < 1 || position > Pages.Count) {
            return;
        }

        SelectedPage = Pages[position - 1];
    }

    partial void OnSelectedPageChanged(ShellPage value) {
        if(_started) {
            Activate(value);
        }
    }

    private void Activate(ShellPage value) {
        if(value == PeoplePage) {
            _ = PeopleAdmin.ActivateAsync();
        } else if(value == HomePage) {
            _ = Status.RefreshAsync();
        } else if(value == SettingsPage) {
            Settings.Refresh();
        }
    }

    private void OpenManualSetup(bool fromWizard) {
        if(fromWizard) {
            Onboarding.Pause();
        } else {
            _manualSetupSaved = false;
        }

        _manualSetupFromWizard = fromWizard;
        ManualSetup.Open();
        Overlay = ManualSetup;
        IsOnboarding = true;
    }

    private void CloseManualSetup(bool saved) {
        _manualSetupSaved |= saved;
        if(_manualSetupFromWizard) {
            _manualSetupFromWizard = false;
            Overlay = Onboarding;
            Onboarding.Continue();
            return;
        }

        CloseOnboarding(_manualSetupSaved);
    }

    private void CloseOnboarding(bool restartRequired) {
        _manualSetupSaved = false;
        Overlay = Onboarding;
        IsOnboarding = false;
        UpdateTitle(_services.Environment.Reload());
        Settings.Refresh();
        if(restartRequired) {
            Settings.MarkRestartRequired();
        }

        SelectedPage = _pageBeforeOnboarding;
        _ = Status.RefreshAsync();
    }

    private void ReviewPending() {
        PeopleAdmin.ShowPending();
        SelectedPage = PeoplePage;
    }

    private void OnPendingChanged(object? sender, PropertyChangedEventArgs e) {
        if(e.PropertyName == nameof(StatusViewModel.PendingCount)) {
            PeoplePage.Badge = sender is PeopleViewModel people ? people.PendingCount : Status.PendingCount;
        }
    }

    private void UpdateTitle(BotEnvironmentSnapshot environment) {
        Title = environment.AssistantName is { } name ? $"IAConector · {name}" : "IAConector";
    }
}
