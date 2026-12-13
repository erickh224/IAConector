using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ScreensRenderingTests {

    private const string _area = "panel";

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1024, 700)]
    [InlineData(1280, 800)]
    public async Task Every_dashboard_screen_renders_in_both_themes(int width, int height) {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var size = $"{width}x{height}-{DesktopHeadless.ThemeName(theme)}";

                await CaptureAsync(found, $"inicio-{size}", width, height, theme, panel => {
                    panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 3,
                        lastError: new LastErrorInfo(panel.Time.GetUtcNow().AddMinutes(-12), "herdr no respondió al abrir la sesión «api»."));
                    return Task.CompletedTask;
                });

                await CaptureAsync(found, $"inicio-detenido-{size}", width, height, theme, _ => Task.CompletedTask);

                await CaptureAsync(found, $"inicio-configuracion-incompleta-{size}", width, height, theme, panel => {
                    panel.Settings.Overview = FakeSettingsReader.Complete with { ForumChatId = null };
                    return Task.CompletedTask;
                }, afterStart: panel => panel.Onboarding.Close());

                await CaptureAsync(found, $"personas-pin-{size}", width, height, theme, panel => {
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    return Task.Delay(30);
                });

                await CaptureAsync(found, $"personas-crear-pin-{size}", width, height, theme, panel => {
                    panel.Channel.Pin = new PinStateInfo(false, null);
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    return Task.Delay(30);
                });

                await CaptureAsync(found, $"personas-{size}", width, height, theme, async panel => {
                    panel.Channel.People = [.. PanelHarness.SamplePeople(panel.Time.GetUtcNow().UtcDateTime)];
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    await Task.Delay(30);
                    await panel.UnlockPeopleAsync();
                });

                await CaptureAsync(found, $"personas-pendientes-vacio-{size}", width, height, theme, async panel => {
                    panel.Channel.People = [.. PanelHarness.SamplePeople(panel.Time.GetUtcNow().UtcDateTime).Where(p => p.State != "pending")];
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    await Task.Delay(30);
                    await panel.UnlockPeopleAsync();
                    panel.People.SelectedFilter = panel.People.Filters.Single(f => Equals(f.Value, PeopleFilter.Pending));
                });

                await CaptureAsync(found, $"asistente-al-abrir-{size}", width, height, theme, panel => {
                    panel.Settings.Overview = FakeSettingsReader.Unconfigured;
                    return Task.CompletedTask;
                }, new PanelHarness(onboarding: OnboardingFlowFactory.Real));

                await CaptureAsync(found, $"configuracion-manual-{size}", width, height, theme, panel => {
                    panel.Shell.SelectedPage = panel.Shell.SettingsPage;
                    panel.Shell.OpenOnboarding(new OnboardingRequest(OnboardingSection.ManualSetup));
                    return Task.CompletedTask;
                });

                await CaptureAsync(found, $"configuracion-{size}", width, height, theme, panel => {
                    panel.Shell.SelectedPage = panel.Shell.SettingsPage;
                    panel.SettingsPage.MarkRestartRequired();
                    return Task.CompletedTask;
                });

                await CaptureAsync(found, $"configuracion-apariencia-{size}", width, height, theme, panel => {
                    panel.SettingsPage.ReduceMotion = true;
                    panel.Shell.SelectedPage = panel.Shell.SettingsPage;
                    return Task.CompletedTask;
                }, beforeCapture: window => window.GetVisualDescendants().OfType<Card>().Single(card => card.Header == "Apariencia").BringIntoView());
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task Home_and_people_render_crisp_at_150_percent_scaling() {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var home = new PanelHarness();
                home.Channel.Status = StatusViewModelTests.RunningStatus(pending: 3);
                await CaptureScaledAsync(found, home, $"inicio-1024x700-150-{DesktopHeadless.ThemeName(theme)}", theme, _ => Task.CompletedTask);

                var people = new PanelHarness();
                people.Channel.People = [.. PanelHarness.SamplePeople(people.Time.GetUtcNow().UtcDateTime)];
                await CaptureScaledAsync(found, people, $"personas-1024x700-150-{DesktopHeadless.ThemeName(theme)}", theme, async panel => {
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    await Task.Delay(30);
                    await panel.UnlockPeopleAsync();
                });
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task The_stop_and_block_confirmations_render_as_dialogs_in_both_themes() {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var panel = new PanelHarness(realDialogs: true);
                panel.Channel.Status = StatusViewModelTests.RunningStatus();
                var window = Show(panel, 1024, 700, theme);
                await panel.Shell.StartAsync();
                var stopping = panel.Status.AskStopCommand.ExecuteAsync(null);
                Settle(window);
                if(!DesktopHeadless.Capture(window, _area, $"dialogo-detener-{DesktopHeadless.ThemeName(theme)}")) {
                    found.Add("stop dialog: no frame");
                }

                panel.DialogHost.Current!.Complete(false);
                await stopping;

                panel.Channel.People = [.. PanelHarness.SamplePeople(panel.Time.GetUtcNow().UtcDateTime)];
                panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                await Task.Delay(30);
                await panel.UnlockPeopleAsync();
                var blocking = panel.People.People.First(p => p.CanBlock).BlockCommand.ExecuteAsync(null);
                Settle(window);
                if(!DesktopHeadless.Capture(window, _area, $"dialogo-bloquear-{DesktopHeadless.ThemeName(theme)}")) {
                    found.Add("block dialog: no frame");
                }

                panel.DialogHost.Current!.Complete(false);
                await blocking;
                window.Close();
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task A_wrong_pin_on_people_is_a_warning_with_the_same_reset_hint_as_the_wizard() {
        var seen = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<(MessageSeverity Severity, string Hint)>();
            foreach(var theme in DesktopHeadless.Themes) {
                foreach(var (width, height) in new[] { (640, 480), (1280, 800) }) {
                    var panel = new PanelHarness();
                    panel.Channel.OnUnlock = _ => ChannelResult<AdminSessionInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PinWrong, "PIN incorrecto. Te quedan 4 intentos.", 4));
                    var window = Show(panel, width, height, theme);
                    await panel.Shell.StartAsync();
                    panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                    await Task.Delay(30);
                    await panel.UnlockPeopleAsync();
                    Settle(window);
                    var message = window.GetVisualDescendants().OfType<InlineMessage>().Single(m => m.IsEffectivelyVisible);
                    var hint = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text?.StartsWith("¿Lo olvidaste?", StringComparison.Ordinal) == true);
                    found.Add((message.Severity, hint.Text!));
                    DesktopHeadless.Capture(window, _area, $"personas-pin-incorrecto-{width}x{height}-{DesktopHeadless.ThemeName(theme)}");
                    window.Close();
                }
            }

            return found;
        }, CancellationToken.None);

        seen.Should().AllSatisfy(s => {
            s.Severity.Should().Be(MessageSeverity.Warning);
            s.Hint.Should().Be(PinViewModel.ResetHint);
        });
    }

    [Fact]
    public async Task Rows_keep_their_actions_inline_when_wide_and_move_them_to_the_menu_when_narrow() {
        var visible = await DesktopHeadless.Session.Dispatch(async () => {
            var seen = new Dictionary<int, (int Inline, int Menus)>();
            foreach(var width in new[] { 640, 1280 }) {
                var panel = new PanelHarness();
                panel.Channel.People = [.. PanelHarness.SamplePeople(panel.Time.GetUtcNow().UtcDateTime)];
                var window = Show(panel, width, 800, ThemeVariant.Light);
                panel.Shell.SelectedPage = panel.Shell.PeoplePage;
                await Task.Delay(30);
                await panel.UnlockPeopleAsync();
                Settle(window);
                var inline = window.GetVisualDescendants().OfType<SplitButton>().Count(b => b.IsEffectivelyVisible);
                var menus = window.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && b.Classes.Contains("icon")
                    && Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Más acciones para", StringComparison.Ordinal) == true);
                seen[width] = (inline, menus);
                window.Close();
            }

            return seen;
        }, CancellationToken.None);

        visible[1280].Inline.Should().Be(2);
        visible[1280].Menus.Should().Be(2);
        visible[640].Inline.Should().Be(0);
        visible[640].Menus.Should().Be(5);
    }

    private static async Task CaptureAsync(List<string> found, string name, int width, int height, ThemeVariant theme, Func<PanelHarness, Task> arrange, PanelHarness? harness = null, Action<PanelHarness>? afterStart = null, Action<Window>? beforeCapture = null) {
        var panel = harness ?? new PanelHarness();
        var window = Show(panel, width, height, theme);
        await arrange(panel);
        await panel.Shell.StartAsync();
        afterStart?.Invoke(panel);
        await Task.Delay(10);
        Settle(window);
        if(beforeCapture != null) {
            beforeCapture(window);
            Settle(window);
        }

        var rail = window.GetVisualDescendants().OfType<NavRail>().Single();
        if(rail.IsCompact != (width < WizardFrame.WideWidth)) {
            found.Add($"{name}: rail compact={rail.IsCompact}");
        }

        if(!DesktopHeadless.Capture(window, _area, name)) {
            found.Add($"{name}: no frame");
        }

        window.Close();
    }

    private static async Task CaptureScaledAsync(List<string> found, PanelHarness panel, string name, ThemeVariant theme, Func<PanelHarness, Task> afterStart) {
        var window = Show(panel, 1024, 700, theme);
        window.SetRenderScaling(1.5);
        await panel.Shell.StartAsync();
        await afterStart(panel);
        await Task.Delay(10);
        Settle(window);
        if(!DesktopHeadless.Capture(window, "escala-150", name)) {
            found.Add($"{name}: no frame");
        }

        window.Close();
    }

    private static MainWindow Show(PanelHarness panel, int width, int height, ThemeVariant theme) {
        var window = new MainWindow { DataContext = panel.Shell, Width = width, Height = height, RequestedThemeVariant = theme };
        Motion.SetReduce(window, true);
        window.Show();
        return window;
    }

    private static void Settle(Window window) {
        for(var pass = 0; pass < 3; pass++) {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
