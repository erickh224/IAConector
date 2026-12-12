using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using FluentAssertions;
using IAConector.Desktop;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class DesktopShellHeadlessTests {

    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessDesktopApp)));

    [Fact]
    public async Task The_real_views_render_every_screen_without_binding_errors() {
        var texts = await Session.Value.Dispatch(async () => {
            var channel = new FakeBotChannel { People = [new(Guid.NewGuid(), "Ana", "anap", "Telegram", "5005", null, "pending", null, false)] };
            var environment = new FakeEnvironment();
            var ticker = new ManualTicker();
            var session = new AdminSessionStore(TimeProvider.System);
            var shell = new ShellViewModel(
                new StatusViewModel(channel, new FakeServiceController(), environment, new FakeLauncher(), ticker),
                new SetupViewModel(new FakeSetupService(), new FakeServiceController()),
                new PeopleViewModel(channel, session, new PinViewModel(channel, session, TimeProvider.System, ticker), ticker),
                environment);
            var window = new MainWindow { DataContext = shell };
            window.Show();
            await shell.StartAsync();
            var seen = new List<string> { window.Title! };
            foreach(var page in shell.Pages) {
                shell.SelectedPage = page;
                await Task.Delay(50);
                if(page == shell.PeoplePage) {
                    shell.PeopleAdmin.Pin.Pin = "2468";
                    await shell.PeopleAdmin.Pin.UnlockCommand.ExecuteAsync(null);
                    await Task.Delay(50);
                }

                window.UpdateLayout();
                seen.AddRange(window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty));
                seen.AddRange(window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content as string ?? string.Empty));
            }

            window.Close();
            return seen;
        }, CancellationToken.None);

        texts.Should().Contain("IAConector · Hermes");
        texts.Should().Contain("El bot no está corriendo");
        texts.Should().Contain("Iniciar");
        texts.Should().Contain("Configuración guiada");
        texts.Should().Contain("Validar");
        texts.Should().Contain("Ana");
        texts.Should().Contain("Aprobar como lector");
    }

    public static class HeadlessDesktopApp {
        public static AppBuilder BuildAvaloniaApp() {
            return AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
        }
    }
}