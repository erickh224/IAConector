using AwesomeAssertions;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ShellViewModelTests {

    private readonly FakeSetupService _setupService = new();
    private readonly FakeBotChannel _channel = new();
    private readonly ShellViewModel _shell;

    public ShellViewModelTests() {
        var channel = _channel;
        var ticker = new ManualTicker();
        var session = new AdminSessionStore(TimeProvider.System);
        var environment = new FakeEnvironment();
        _shell = new ShellViewModel(
            new StatusViewModel(channel, new FakeServiceController(), environment, new FakeLauncher(), ticker),
            DesktopTestFactory.Onboarding(channel, session, ticker),
            new SetupViewModel(_setupService, new FakeServiceController()),
            new PeopleViewModel(channel, session, new PinViewModel(channel, session, TimeProvider.System, ticker), ticker),
            environment, new DialogService(), new ToastService(ticker));
    }

    [Fact]
    public void The_sidebar_offers_the_guided_setup_before_the_manual_one_and_the_status_screen_sends_there() {
        _shell.Pages.Select(p => p.Title).Should().Equal("Estado", "Configuración guiada", "Configuración manual", "Personas");

        _shell.Status.OpenSetupCommand.Execute(null);

        _shell.SelectedPage.Should().Be(_shell.OnboardingPage);
    }

    [Fact]
    public async Task The_guided_setup_hands_over_to_the_manual_setup_and_stays_where_it_was() {
        _shell.SelectedPage = _shell.OnboardingPage;
        await OnboardingViewModelTests.WaitForAsync(() => _shell.Onboarding.IsActive);

        _shell.Onboarding.Group.UseManualSetupCommand.Execute(null);

        _shell.SelectedPage.Should().Be(_shell.SetupPage);
        _shell.Onboarding.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_the_guided_setup_returns_to_the_status_page() {
        _shell.SelectedPage = _shell.OnboardingPage;
        await OnboardingViewModelTests.WaitForAsync(() => _shell.Onboarding.IsActive);

        await _shell.Onboarding.LeaveCommand.ExecuteAsync(null);

        _shell.SelectedPage.Should().Be(_shell.StatusPage);
    }

    [Fact]
    public async Task Leaving_the_setup_halfway_and_coming_back_keeps_the_validated_bot_and_the_chosen_chat() {
        _shell.SelectedPage = _shell.SetupPage;
        _shell.Setup.Token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";
        await _shell.Setup.ValidateTokenCommand.ExecuteAsync(null);
        await _shell.Setup.SearchChatsCommand.ExecuteAsync(null);
        _shell.Setup.AcceptChatCommand.Execute(null);

        _shell.SelectedPage = _shell.StatusPage;
        _shell.SelectedPage = _shell.SetupPage;

        _shell.Setup.BotUsername.Should().Be("MiConectorBot");
        _shell.Setup.ChosenForumChatId.Should().Be(-1001);
        _shell.Setup.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Coming_back_after_saving_reloads_the_setup_from_the_file() {
        _shell.SelectedPage = _shell.SetupPage;
        _shell.Setup.Token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";
        await _shell.Setup.ValidateTokenCommand.ExecuteAsync(null);
        await _shell.Setup.SearchChatsCommand.ExecuteAsync(null);
        _shell.Setup.AcceptChatCommand.Execute(null);
        await _shell.Setup.SaveCommand.ExecuteAsync(null);
        _setupService.Snapshot = _setupService.Snapshot with { SuggestedFolder = "C:/otra" };

        _shell.SelectedPage = _shell.StatusPage;
        _shell.SelectedPage = _shell.SetupPage;

        _shell.Setup.Folder.Should().Be("C:/otra");
        _shell.Setup.Saved.Should().BeFalse();
        _shell.Setup.BotReady.Should().BeFalse();
    }
}
