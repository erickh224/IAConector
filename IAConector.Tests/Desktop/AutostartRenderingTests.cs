using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Settings;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class AutostartRenderingTests {

    private const string _area = "autoarranque";

    public static TheoryData<int, int> Sizes => new() { { 640, 480 }, { 1280, 800 } };

    [Theory]
    [MemberData(nameof(Sizes))]
    public async Task The_autostart_section_renders_each_state_in_both_themes(int width, int height) {
        var seen = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var size = $"{width}x{height}-{DesktopHeadless.ThemeName(theme)}";
                found.Add(await CaptureSettingsAsync("apagado", size, width, height, theme, _ => Task.CompletedTask));
                found.Add(await CaptureSettingsAsync("activado", size, width, height, theme, panel => {
                    panel.Controller.Autostart = new AutostartStatus(true, false, false);
                    return panel.SettingsPage.RefreshAutostartAsync();
                }));
                found.Add(await CaptureSettingsAsync("en-pausa", size, width, height, theme, panel => {
                    panel.Controller.Autostart = new AutostartStatus(true, true, false);
                    return panel.SettingsPage.RefreshAutostartAsync();
                }));
                found.Add(await CaptureSettingsAsync("version-anterior", size, width, height, theme, panel => {
                    panel.Controller.Autostart = new AutostartStatus(true, false, true);
                    return panel.SettingsPage.RefreshAutostartAsync();
                }));
                found.Add(await CaptureSettingsAsync("error", size, width, height, theme, panel => {
                    panel.Controller.AutostartResult = new ServiceRunResult(false, "Registro la tarea IAConector-app: Falló (código 1): Acceso denegado.");
                    panel.SettingsPage.AutostartOn = true;
                    return panel.SettingsPage.AutostartUpdate;
                }));
                found.Add(await CaptureHomeDetailsAsync(size, width, height, theme));
            }

            return found;
        }, CancellationToken.None);

        seen.Should().Equal(
            "apagado|Apagado|", "activado|Activado|", "en-pausa|En pausa|En pausa", "version-anterior|Activado|Tarea de una versión anterior",
            "error|Apagado|No pude cambiar el arranque automático", "detalles|Activado|Corriendo (PID 4100)",
            "apagado|Apagado|", "activado|Activado|", "en-pausa|En pausa|En pausa", "version-anterior|Activado|Tarea de una versión anterior",
            "error|Apagado|No pude cambiar el arranque automático", "detalles|Activado|Corriendo (PID 4100)");
    }

    private static async Task<string> CaptureSettingsAsync(string state, string size, int width, int height, ThemeVariant theme, Func<PanelHarness, Task> arrange) {
        var panel = new PanelHarness();
        var window = Show(panel, width, height, theme);
        await panel.Shell.StartAsync();
        panel.Shell.SelectedPage = panel.Shell.SettingsPage;
        await arrange(panel);
        Settle(window);
        var card = window.GetVisualDescendants().OfType<Card>().Single(c => c.Header == "Arranque automático");
        card.BringIntoView();
        Settle(window);
        var toggle = card.GetVisualDescendants().OfType<ToggleSwitch>().Single();
        AutomationProperties.GetName(toggle).Should().Be(SettingsViewModel.AutostartLabel);
        var row = card.GetVisualDescendants().OfType<SettingRow>().Single();
        var message = card.GetVisualDescendants().OfType<InlineMessage>().SingleOrDefault(m => m.IsEffectivelyVisible);
        DesktopHeadless.Capture(window, _area, $"configuracion-{state}-{size}").Should().BeTrue();
        window.Close();
        return $"{state}|{row.Value}|{message?.Title}";
    }

    private static async Task<string> CaptureHomeDetailsAsync(string size, int width, int height, ThemeVariant theme) {
        var panel = new PanelHarness();
        panel.Channel.Status = StatusViewModelTests.RunningStatus();
        panel.Controller.State = new BotProcessState(true, 4321, 4100);
        panel.Controller.Autostart = new AutostartStatus(true, false, false);
        var window = Show(panel, width, height, theme);
        await panel.Shell.StartAsync();
        Settle(window);
        var details = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "TechnicalDetails");
        details.IsExpanded = true;
        Settle(window);
        details.BringIntoView();
        Settle(window);
        var rows = details.GetVisualDescendants().OfType<KeyValueRow>().ToDictionary(r => r.Label ?? string.Empty, r => r.Value);
        DesktopHeadless.Capture(window, _area, $"inicio-detalles-tecnicos-{size}").Should().BeTrue();
        window.Close();
        return $"detalles|{rows["Arranque automático"]}|{rows["Supervisor"]}";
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