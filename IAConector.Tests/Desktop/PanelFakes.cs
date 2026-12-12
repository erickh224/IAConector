using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Settings;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

internal sealed class FakeSettingsReader : IBotSettingsReader {

    public static BotSettingsOverview Complete { get; } = new(
        Path.Combine(Path.GetTempPath(), "iaconector-tests", "desktop-env", "config.json"),
        true,
        "MiConectorBot",
        ["Erick"],
        "-1001234567890",
        "C:\\repos",
        new UserConfigWritableSessions(false, ["api", "web"]),
        "Hermes",
        false);

    public static BotSettingsOverview Unconfigured { get; } = BotSettingsOverview.Empty(Complete.ConfigPath);

    public BotSettingsOverview Overview { get; set; } = Complete;

    public int Reads { get; private set; }

    public BotSettingsOverview Read() {
        Reads++;
        return Overview;
    }
}

internal sealed class FakeThemeService : IThemeService {

    public ThemePreference Current { get; set; } = ThemePreference.System;

    public List<ThemePreference> Applied { get; } = [];

    public void Apply(ThemePreference preference) {
        Current = preference;
        Applied.Add(preference);
    }
}

internal sealed class FakeDialogs : IDialogService {

    public bool Answer { get; set; } = true;

    public List<ConfirmRequest> Asked { get; } = [];

    public Task<bool> ConfirmAsync(ConfirmRequest request) {
        Asked.Add(request);
        return Task.FromResult(Answer);
    }
}

internal sealed class FakeToasts : IToastService {

    public List<(string Text, MessageSeverity Severity)> Shown { get; } = [];

    public void Show(string text, MessageSeverity severity = MessageSeverity.Success) {
        Shown.Add((text, severity));
    }
}

internal sealed class FakeOnboarding : IOnboardingFlow {

    public List<OnboardingRequest> Opened { get; } = [];

    public event EventHandler<OnboardingClosedEventArgs>? Closed;

    public void Open(OnboardingRequest request) {
        Opened.Add(request);
    }

    public void Close(bool restartRequired = false) {
        Closed?.Invoke(this, new OnboardingClosedEventArgs(restartRequired));
    }
}

internal sealed class PanelHarness {

    public PanelHarness(bool realDialogs = false, Func<PanelHarness, IOnboardingFlow>? onboarding = null) {
        Session = new AdminSessionStore(Time);
        ToastHost = new ToastService(Ticker);
        Dialogs = realDialogs ? DialogHost : new FakeDialogs();
        Flow = onboarding?.Invoke(this) ?? Onboarding;
        var status = new StatusViewModel(new StatusServices(Channel, Controller, Environment, Settings, Files, Links, Dialogs, Toasts, Time, Ticker));
        var pin = new PinViewModel(Channel, Session, Time, Ticker);
        var people = new PeopleViewModel(new PeopleServices(Channel, Session, Dialogs, Toasts, Time, Ticker), pin);
        var settings = new SettingsViewModel(new SettingsServices(Settings, Environment, Theme, Controller, Files, Toasts));
        Shell = new ShellViewModel(status, people, settings, new ShellServices(Flow, Environment, Settings, DialogHost, ToastHost));
    }

    public FakeBotChannel Channel { get; } = new();

    public FakeServiceController Controller { get; } = new();

    public FakeEnvironment Environment { get; } = new();

    public FakeSettingsReader Settings { get; } = new();

    public FakeLauncher Files { get; } = new();

    public FakeLinks Links { get; } = new();

    public IDialogService Dialogs { get; }

    public FakeToasts Toasts { get; } = new();

    public ManualTimeProvider Time { get; } = new();

    public ManualTicker Ticker { get; } = new();

    public FakeThemeService Theme { get; } = new();

    public FakeOnboarding Onboarding { get; } = new();

    public IOnboardingFlow Flow { get; }

    public AdminSessionStore Session { get; }

    public DialogService DialogHost { get; } = new();

    public ToastService ToastHost { get; }

    public ShellViewModel Shell { get; }

    public StatusViewModel Status => Shell.Status;

    public PeopleViewModel People => Shell.PeopleAdmin;

    public PinViewModel Pin => Shell.PeopleAdmin.Pin;

    public SettingsViewModel SettingsPage => Shell.Settings;

    public static IReadOnlyList<AccessPersonInfo> SamplePeople(DateTime now) => [
        new(Guid.NewGuid(), "Ana Pérez", "anap", "Telegram", "5005", null, AccessStates.Pending, now.AddMinutes(-5), false),
        new(Guid.NewGuid(), "Bruno Díaz", "bdiaz", "Telegram", "5008", null, AccessStates.Pending, now.AddMinutes(-40), false),
        new(Guid.NewGuid(), "Luis Mora", "lmora", "Telegram", "5006", "operator", AccessStates.Active, now.AddHours(-2), false),
        new(Guid.NewGuid(), "Carla Ríos", "crios", "Telegram", "5009", "reader", AccessStates.Active, now.AddDays(-3), false),
        new(Guid.NewGuid(), "Diego Soto", null, "Telegram", "5010", "reader", AccessStates.Blocked, now.AddDays(-12), false),
        new(Guid.NewGuid(), "Erick", "erick", "Telegram", "5007", "owner", AccessStates.Active, now.AddMinutes(-1), true)
    ];

    public async Task UnlockPeopleAsync() {
        await People.ActivateAsync();
        Pin.Pin = "2468";
        await Pin.UnlockCommand.ExecuteAsync(null);
        await Task.Yield();
    }
}

internal static class LegacyFlowFactory {

    public static InterimOnboardingViewModel Interim(FakeBotChannel channel, AdminSessionStore session, ManualTicker ticker) {
        return new InterimOnboardingViewModel(DesktopTestFactory.Pairing(channel, session, ticker), new SetupViewModel(new FakeSetupService(), new FakeServiceController()));
    }
}
