using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class KeyboardAccessibilityTests {

    private const int _maxTabs = 45;

    [Fact]
    public async Task Every_tab_stop_of_the_wizard_has_a_spoken_name() {
        var unnamed = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var (name, arrange) in WizardSteps) {
                var channel = new FakeBotChannel { Status = OnboardingViewModelTests.TelegramUp() };
                var progress = new FakeSetupProgressStore();
                var flow = DesktopTestFactory.Onboarding(channel, new AdminSessionStore(TimeProvider.System), new ManualTicker(), new FakeSetupService(), progress,
                    new FakeServiceController());
                var window = DesktopHeadless.Show(new ContentControl { Content = flow }, 1280, 800, ThemeVariant.Light);
                Motion.SetReduce(window, true);
                await arrange(flow, progress, channel);
                await Task.Delay(30);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                found.AddRange(UnnamedTabStops(window).Select(stop => $"{name}: {stop}"));
                await flow.LeaveCommand.ExecuteAsync(null);
                window.Close();
                flow.Dispose();
            }

            return found;
        }, CancellationToken.None);

        unnamed.Should().BeEmpty();
    }

    [Fact]
    public async Task Every_tab_stop_of_the_dashboard_has_a_spoken_name() {
        var unnamed = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var page in new[] { "Inicio", "Personas", "Configuración" }) {
                var panel = new PanelHarness();
                panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 2);
                panel.Channel.People = [.. PanelHarness.SamplePeople(panel.Time.GetUtcNow().UtcDateTime)];
                var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
                window.Show();
                Motion.SetReduce(window, true);
                await panel.Shell.StartAsync();
                panel.Shell.SelectedPage = panel.Shell.Pages.Single(p => p.Title == page);
                await Task.Delay(30);
                if(panel.Shell.SelectedPage == panel.Shell.PeoplePage) {
                    await panel.UnlockPeopleAsync();
                }

                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                found.AddRange(UnnamedTabStops(window).Select(stop => $"{page}: {stop}"));
                window.Close();
            }

            return found;
        }, CancellationToken.None);

        unnamed.Should().BeEmpty();
    }

    private static List<string> UnnamedTabStops(Window window) {
        var found = new List<string>();
        Control? first = null;
        for(var press = 0; press < _maxTabs; press++) {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Dispatcher.UIThread.RunJobs();
            if(window.FocusManager?.GetFocusedElement() is not Control focused || ReferenceEquals(first, focused)) {
                break;
            }

            first ??= focused;
            var spoken = ControlAutomationPeer.CreatePeerForElement(focused).GetName();
            if(string.IsNullOrWhiteSpace(spoken) || spoken.StartsWith("Avalonia.", StringComparison.Ordinal)) {
                found.Add($"{focused.GetType().Name} «{spoken}»");
            }
        }

        return found;
    }

    private static IEnumerable<(string Name, Func<OnboardingViewModel, FakeSetupProgressStore, FakeBotChannel, Task> Arrange)> WizardSteps => [
        ("Bienvenida", async (flow, _, _) => await flow.BeginAsync()),
        ("Bot", async (flow, _, _) => {
            await flow.BeginAsync();
            await flow.Welcome.PrimaryCommand.ExecuteAsync(null);
        }),
        ("Tú", async (flow, progress, _) => {
            progress.Progress = OnboardingSamples.WithBot;
            await flow.BeginAsync();
        }),
        ("Grupo", async (flow, progress, _) => {
            progress.Progress = OnboardingSamples.WithOwner;
            await flow.BeginAsync();
        }),
        ("Espacio", async (flow, progress, _) => {
            progress.Progress = OnboardingSamples.WithGroup;
            await flow.BeginAsync();
        }),
        ("Protege", async (flow, progress, channel) => {
            channel.Pin = new PinStateInfo(false, null);
            progress.Progress = OnboardingSamples.WithGroup;
            await flow.BeginAsync();
            await flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        }),
        ("Listo", async (flow, progress, _) => {
            progress.Progress = OnboardingSamples.WithGroup;
            await flow.BeginAsync();
            await flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        })
    ];
}
