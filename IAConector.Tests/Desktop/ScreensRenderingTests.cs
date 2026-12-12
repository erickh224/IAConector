using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ScreensRenderingTests {

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1024, 700)]
    [InlineData(1280, 800)]
    public async Task Every_screen_renders_with_the_new_base_in_both_themes(int width, int height) {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                var (shell, window) = ShowShell(width, height, theme);
                await shell.StartAsync();
                foreach(var page in shell.Pages) {
                    shell.SelectedPage = page;
                    await Task.Delay(50);
                    if(page == shell.PeoplePage && !shell.PeopleAdmin.IsUnlocked) {
                        shell.PeopleAdmin.Pin.Pin = "2468";
                        await shell.PeopleAdmin.Pin.UnlockCommand.ExecuteAsync(null);
                        await Task.Delay(50);
                    }

                    window.UpdateLayout();
                    var rail = window.GetVisualDescendants().OfType<NavRail>().Single();
                    if(rail.IsCompact != width < WizardFrame.WideWidth) {
                        found.Add($"{page.Title}: rail compact={rail.IsCompact} at {width}");
                    }

                    if(!DesktopHeadless.Capture(window, "base-visual", $"pantalla-{Slug(page.Title)}-{width}x{height}-{DesktopHeadless.ThemeName(theme)}")) {
                        found.Add($"{page.Title}: no frame");
                    }
                }

                window.Close();
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    private static (ShellViewModel Shell, Window Window) ShowShell(int width, int height, Avalonia.Styling.ThemeVariant theme) {
        var channel = new FakeBotChannel {
            Status = StatusViewModelTests.RunningStatus(),
            People = [
                new(Guid.NewGuid(), "Ana Pérez", "anap", "Telegram", "5005", null, "pending", DateTime.UtcNow.AddMinutes(-5), false),
                new(Guid.NewGuid(), "Luis Mora", "lmora", "Telegram", "5006", "operator", "active", DateTime.UtcNow.AddHours(-2), false),
                new(Guid.NewGuid(), "Erick", "erick", "Telegram", "5007", "operator", "active", DateTime.UtcNow, true)
            ]
        };
        var environment = new FakeEnvironment();
        var ticker = new ManualTicker();
        var session = new AdminSessionStore(TimeProvider.System);
        var shell = new ShellViewModel(
            new StatusViewModel(channel, new FakeServiceController { State = new(true, 4321) }, environment, new FakeLauncher(), ticker),
            DesktopTestFactory.Onboarding(channel, session, ticker),
            new SetupViewModel(new FakeSetupService(), new FakeServiceController()),
            new PeopleViewModel(channel, session, new PinViewModel(channel, session, TimeProvider.System, ticker), ticker),
            environment, new DialogService(), new ToastService(ticker));
        var window = new MainWindow { DataContext = shell, Width = width, Height = height, RequestedThemeVariant = theme };
        window.Show();
        return (shell, window);
    }

    private static string Slug(string title) {
        return title.ToLowerInvariant().Replace(' ', '-').Replace('ó', 'o').Replace('í', 'i').Replace('á', 'a');
    }
}
