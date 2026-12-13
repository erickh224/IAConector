using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Tests.Desktop;

public sealed class InstallerRenderingTests {

    private const string _area = "instalador";

    public static TheoryData<int, int> Sizes => new() { { 640, 480 }, { 1280, 800 } };

    [Theory]
    [MemberData(nameof(Sizes))]
    public async Task The_updates_section_renders_each_state_in_both_themes(int width, int height) {
        var seen = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var size = $"{width}x{height}-{DesktopHeadless.ThemeName(theme)}";
                found.Add(await CaptureUpdatesAsync("sin-instalador", size, width, height, theme, new FakeAppUpdater { Installation = new InstallInfo(false, "1.0.0-202612131200", null) },
                    _ => Task.CompletedTask));
                found.Add(await CaptureUpdatesAsync("al-dia", size, width, height, theme, new FakeAppUpdater(), panel => panel.SettingsPage.Updates.CheckCommand.ExecuteAsync(null)));
                found.Add(await CaptureUpdatesAsync("disponible", size, width, height, theme, new FakeAppUpdater { Available = new AvailableUpdate("1.3.0") },
                    panel => panel.SettingsPage.Updates.CheckCommand.ExecuteAsync(null)));
                found.Add(await CaptureUpdatesAsync("descargando", size, width, height, theme,
                    new FakeAppUpdater { Available = new AvailableUpdate("1.3.0"), DownloadGate = new TaskCompletionSource() }, async panel => {
                        await panel.SettingsPage.Updates.CheckCommand.ExecuteAsync(null);
                        _ = panel.SettingsPage.Updates.ApplyCommand.ExecuteAsync(null);
                    }));
                found.Add(await CaptureUpdatesAsync("error", size, width, height, theme,
                    new FakeAppUpdater { CheckFailure = new UpdateFeedMissingException(@"C:\Users\ana\IAConector-actualizaciones") },
                    panel => panel.SettingsPage.Updates.CheckCommand.ExecuteAsync(null)));
                found.Add(await CaptureHomeDetailsAsync(size, width, height, theme));
            }

            return found;
        }, CancellationToken.None);

        string[] once = [
            "sin-instalador|Sin instalador|Sin instalador", "al-dia|Tienes la última versión.|", "disponible|Hay una versión nueva: 1.3.0.|",
            "descargando|Descargando la versión 1.3.0… 40 %|", "error|No pude terminar.|No pude actualizar", "detalles|1.2.0 (instalador de Windows)"
        ];
        seen.Should().Equal([.. once, .. once]);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public async Task The_install_consent_renders_in_both_themes(int width, int height) {
        var seen = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var size = $"{width}x{height}-{DesktopHeadless.ThemeName(theme)}";
                found.Add(await CaptureWelcomeAsync("herramientas-faltan", size, width, height, theme, (_, _) => Task.CompletedTask));
                found.Add(await CaptureWelcomeAsync("confirmar-instalacion", size, width, height, theme, (welcome, _) => {
                    welcome.AskInstallCommand.Execute(welcome.Tools.Single(t => t.Tool == "claude"));
                    return Task.CompletedTask;
                }));
                found.Add(await CaptureWelcomeAsync("instalando", size, width, height, theme, (welcome, installer) => {
                    installer.Gate = new TaskCompletionSource();
                    welcome.AskInstallCommand.Execute(welcome.Tools.Single(t => t.Tool == "herdr"));
                    _ = welcome.ConfirmInstallCommand.ExecuteAsync(null);
                    return Task.CompletedTask;
                }));
                found.Add(await CaptureWelcomeAsync("instalacion-fallida", size, width, height, theme, async (welcome, installer) => {
                    installer.Result = new CommandResult(1, "Error: 403 Forbidden");
                    welcome.AskInstallCommand.Execute(welcome.Tools.Single(t => t.Tool == "claude"));
                    await welcome.ConfirmInstallCommand.ExecuteAsync(null);
                }));
            }

            return found;
        }, CancellationToken.None);

        string[] once = ["herramientas-faltan|False|False", "confirmar-instalacion|True|False", "instalando|False|True", "instalacion-fallida|False|False"];
        seen.Should().Equal([.. once, .. once]);
    }

    [Fact]
    public async Task Every_new_tab_stop_has_a_spoken_name() {
        var unnamed = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            var panel = new PanelHarness(updater: new FakeAppUpdater { Available = new AvailableUpdate("1.3.0") });
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            Motion.SetReduce(window, true);
            await panel.Shell.StartAsync();
            panel.Shell.SelectedPage = panel.Shell.SettingsPage;
            await panel.SettingsPage.Updates.CheckCommand.ExecuteAsync(null);
            Settle(window);
            var card = window.GetVisualDescendants().OfType<Card>().Single(c => c.Header == "Actualizaciones");
            card.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible).Focus();
            Settle(window);
            found.AddRange(KeyboardAccessibilityTests.UnnamedTabStops(window).Select(stop => $"Actualizaciones: {stop}"));
            window.Close();

            var installer = new FakeToolInstaller();
            var setup = new FakeSetupService();
            setup.Snapshot = setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: false, claude: false) };
            var flow = DesktopTestFactory.Onboarding(new FakeBotChannel(), new AdminSessionStore(TimeProvider.System), new ManualTicker(), setup, installer: installer);
            var wizard = DesktopHeadless.Show(new ContentControl { Content = flow }, 1280, 800, ThemeVariant.Light);
            Motion.SetReduce(wizard, true);
            await flow.BeginAsync();
            flow.Welcome.AskInstallCommand.Execute(flow.Welcome.Tools.Single(t => t.Tool == "claude"));
            Settle(wizard);
            found.AddRange(KeyboardAccessibilityTests.UnnamedTabStops(wizard).Select(stop => $"Bienvenida: {stop}"));
            installer.Ran.Should().BeEmpty();
            await flow.LeaveCommand.ExecuteAsync(null);
            wizard.Close();
            flow.Dispose();
            return found;
        }, CancellationToken.None);

        unnamed.Should().BeEmpty();
    }

    private static async Task<string> CaptureUpdatesAsync(string state, string size, int width, int height, ThemeVariant theme, FakeAppUpdater updater, Func<PanelHarness, Task> arrange) {
        var panel = new PanelHarness(updater: updater);
        var window = Show(panel, width, height, theme);
        await panel.Shell.StartAsync();
        panel.Shell.SelectedPage = panel.Shell.SettingsPage;
        await arrange(panel);
        Settle(window);
        var card = window.GetVisualDescendants().OfType<Card>().Single(c => c.Header == "Actualizaciones");
        card.BringIntoView();
        Settle(window);
        var status = card.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "UpdateStatus");
        var message = card.GetVisualDescendants().OfType<InlineMessage>().FirstOrDefault(m => m.IsEffectivelyVisible);
        DesktopHeadless.Capture(window, _area, $"actualizaciones-{state}-{size}").Should().BeTrue();
        var summary = $"{state}|{(status.IsEffectivelyVisible ? status.Text : "Sin instalador")}|{message?.Title}";
        updater.DownloadGate?.TrySetResult();
        window.Close();
        return summary;
    }

    private static async Task<string> CaptureHomeDetailsAsync(string size, int width, int height, ThemeVariant theme) {
        var panel = new PanelHarness();
        panel.Channel.Status = StatusViewModelTests.RunningStatus();
        panel.Controller.State = new BotProcessState(true, 4321, 4100);
        var window = Show(panel, width, height, theme);
        await panel.Shell.StartAsync();
        Settle(window);
        var details = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "TechnicalDetails");
        details.IsExpanded = true;
        Settle(window);
        details.BringIntoView();
        Settle(window);
        var rows = details.GetVisualDescendants().OfType<KeyValueRow>().ToDictionary(r => r.Label ?? string.Empty, r => r.Value);
        DesktopHeadless.Capture(window, _area, $"inicio-version-instalada-{size}").Should().BeTrue();
        window.Close();
        return $"detalles|{rows["Versión instalada"]}";
    }

    private static async Task<string> CaptureWelcomeAsync(string state, string size, int width, int height, ThemeVariant theme, Func<WelcomeStepViewModel, FakeToolInstaller, Task> arrange) {
        var installer = new FakeToolInstaller();
        var setup = new FakeSetupService();
        setup.Snapshot = setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: false, claude: false) };
        var flow = DesktopTestFactory.Onboarding(new FakeBotChannel(), new AdminSessionStore(TimeProvider.System), new ManualTicker(), setup, installer: installer);
        var window = DesktopHeadless.Show(new ContentControl { Content = flow }, width, height, theme);
        Motion.SetReduce(window, true);
        await flow.BeginAsync();
        await arrange(flow.Welcome, installer);
        Settle(window);
        var consent = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "InstallConsent");
        var target = consent.IsEffectivelyVisible ? consent : (Control?)window.GetVisualDescendants().OfType<InlineMessage>().FirstOrDefault(m => m.IsEffectivelyVisible && m.Title == "No pude instalarla");
        target?.BringIntoView();
        Settle(window);
        DesktopHeadless.Capture(window, _area, $"bienvenida-{state}-{size}").Should().BeTrue();
        var summary = $"{state}|{consent.IsEffectivelyVisible}|{flow.Welcome.IsInstalling}";
        installer.Gate?.TrySetResult();
        await flow.Welcome.Installation;
        await flow.LeaveCommand.ExecuteAsync(null);
        window.Close();
        flow.Dispose();
        return summary;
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