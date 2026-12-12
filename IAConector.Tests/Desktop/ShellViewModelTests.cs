using Avalonia;
using AwesomeAssertions;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Shell;

namespace IAConector.Tests.Desktop;

public sealed class ShellViewModelTests {

    private readonly PanelHarness _panel = new();

    private ShellViewModel Shell => _panel.Shell;

    [Fact]
    public void The_rail_has_three_destinations_and_opens_on_home() {
        Shell.Pages.Select(p => p.Title).Should().Equal("Inicio", "Personas", "Configuración");
        Shell.Pages.Select(p => p.IconKey).Should().Equal("Icon.Home", "Icon.People", "Icon.Settings");
        Shell.SelectedPage.Should().Be(Shell.HomePage);
        Shell.IsDashboard.Should().BeTrue();
        Shell.Title.Should().Be("IAConector · Hermes");
    }

    [Fact]
    public async Task A_complete_configuration_starts_on_the_dashboard() {
        await Shell.StartAsync();

        Shell.IsOnboarding.Should().BeFalse();
        _panel.Onboarding.Opened.Should().BeEmpty();
    }

    [Fact]
    public async Task Without_token_owner_and_group_the_window_shows_only_the_wizard() {
        _panel.Settings.Overview = FakeSettingsReader.Unconfigured;

        await Shell.StartAsync();

        Shell.IsOnboarding.Should().BeTrue();
        Shell.IsDashboard.Should().BeFalse();
        _panel.Onboarding.Opened.Should().Equal(OnboardingRequest.Resume);
    }

    [Fact]
    public async Task Leaving_the_wizard_returns_to_the_dashboard_and_reloads_the_configuration() {
        _panel.Settings.Overview = FakeSettingsReader.Unconfigured;
        await Shell.StartAsync();
        var reloads = _panel.Environment.Reloads;
        _panel.Settings.Overview = FakeSettingsReader.Complete;

        _panel.Onboarding.Close();

        Shell.IsOnboarding.Should().BeFalse();
        Shell.SelectedPage.Should().Be(Shell.HomePage);
        _panel.Environment.Reloads.Should().BeGreaterThan(reloads);
        Shell.Settings.IsComplete.Should().BeTrue();
        Shell.Settings.RestartPending.Should().BeFalse();
    }

    [Fact]
    public void A_settings_section_opens_its_short_flow_and_comes_back_to_settings_asking_for_a_restart() {
        Shell.SelectedPage = Shell.SettingsPage;

        Shell.Settings.ChangeCommand.Execute(OnboardingSection.Workspace);

        Shell.IsOnboarding.Should().BeTrue();
        _panel.Onboarding.Opened.Should().Equal(new OnboardingRequest(OnboardingSection.Workspace));
        _panel.Onboarding.Opened[0].IsShortFlow.Should().BeTrue();

        _panel.Onboarding.Close(restartRequired: true);

        Shell.IsOnboarding.Should().BeFalse();
        Shell.SelectedPage.Should().Be(Shell.SettingsPage);
        Shell.Settings.RestartPending.Should().BeTrue();
    }

    [Fact]
    public void The_manual_setup_from_settings_opens_full_screen_and_returns_to_settings() {
        Shell.SelectedPage = Shell.SettingsPage;

        Shell.Settings.ChangeCommand.Execute(OnboardingSection.ManualSetup);

        Shell.IsOnboarding.Should().BeTrue();
        Shell.Overlay.Should().Be(Shell.ManualSetup);
        _panel.Onboarding.Opened.Should().BeEmpty();

        Shell.ManualSetup.CloseCommand.Execute(null);

        Shell.IsOnboarding.Should().BeFalse();
        Shell.SelectedPage.Should().Be(Shell.SettingsPage);
        Shell.Settings.RestartPending.Should().BeFalse();
    }

    [Fact]
    public void The_wizard_hands_over_to_the_manual_setup_and_takes_back_where_it_paused() {
        Shell.OpenOnboarding(OnboardingRequest.Resume);

        _panel.Onboarding.RequestManualSetup();

        Shell.Overlay.Should().Be(Shell.ManualSetup);
        _panel.Onboarding.Calls.Should().Equal("Pause");

        Shell.ManualSetup.CloseCommand.Execute(null);

        Shell.IsOnboarding.Should().BeTrue();
        Shell.Overlay.Should().Be(Shell.Onboarding);
        _panel.Onboarding.Calls.Should().Equal("Pause", "Continue");
    }

    [Fact]
    public void A_completed_wizard_that_restarted_the_bot_does_not_ask_for_another_restart() {
        Shell.OpenOnboarding(OnboardingRequest.Resume);

        _panel.Onboarding.Close(restartRequired: false, outcome: OnboardingOutcome.Completed);

        Shell.IsOnboarding.Should().BeFalse();
        Shell.Settings.RestartPending.Should().BeFalse();
    }

    [Fact]
    public void Repeating_the_guided_setup_starts_the_wizard_over() {
        Shell.Settings.RepeatOnboardingCommand.Execute(null);

        _panel.Onboarding.Opened.Should().Equal(OnboardingRequest.Again);
        _panel.Onboarding.Opened[0].StartOver.Should().BeTrue();
    }

    [Fact]
    public void The_home_page_sends_to_the_wizard_when_setup_is_missing() {
        Shell.Status.ContinueSetupCommand.Execute(null);

        Shell.IsOnboarding.Should().BeTrue();
        _panel.Onboarding.Opened.Should().Equal(OnboardingRequest.Resume);
    }

    [Fact]
    public async Task Pending_requests_show_as_a_badge_and_review_opens_people_filtered_by_pending() {
        _panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 3);

        await Shell.StartAsync();
        Shell.PeoplePage.Badge.Should().Be(3);
        Shell.PeoplePage.BadgeText.Should().Be("3");

        Shell.Status.ReviewPendingCommand.Execute(null);

        Shell.SelectedPage.Should().Be(Shell.PeoplePage);
        Shell.PeopleAdmin.Filter.Should().Be(PeopleFilter.Pending);
    }

    [Fact]
    public async Task The_people_list_keeps_the_badge_up_to_date_once_unlocked() {
        _panel.Channel.People = [.. PanelHarness.SamplePeople(_panel.Time.GetUtcNow().UtcDateTime)];

        await _panel.UnlockPeopleAsync();

        Shell.PeoplePage.Badge.Should().Be(2);
    }

    [Fact]
    public void Ctrl_and_a_number_go_to_that_page_but_not_while_the_wizard_is_open() {
        Shell.GoToCommand.Execute("3");
        Shell.SelectedPage.Should().Be(Shell.SettingsPage);

        Shell.GoToCommand.Execute("2");
        Shell.SelectedPage.Should().Be(Shell.PeoplePage);

        Shell.GoToCommand.Execute("9");
        Shell.SelectedPage.Should().Be(Shell.PeoplePage);

        Shell.OpenOnboarding(OnboardingRequest.Resume);
        Shell.GoToCommand.Execute("1");
        Shell.SelectedPage.Should().Be(Shell.PeoplePage);
    }

    [Theory]
    [InlineData(640, ShellLayout.Compact)]
    [InlineData(719, ShellLayout.Compact)]
    [InlineData(720, ShellLayout.Medium)]
    [InlineData(1007, ShellLayout.Medium)]
    [InlineData(1008, ShellLayout.Wide)]
    [InlineData(1600, ShellLayout.Wide)]
    public void The_layout_follows_the_window_width(double width, ShellLayout expected) {
        ShellViewModel.LayoutFor(width).Should().Be(expected);

        Shell.UpdateLayout(width);
        Shell.Layout.Should().Be(expected);
    }

    [Fact]
    public void The_first_size_shrinks_to_ninety_percent_of_a_small_work_area_but_never_grows() {
        var laptop = new Size(1366 / 1.25, 728 / 1.25);

        ShellViewModel.FitToWorkArea(new Size(1040, 720), laptop).Should().Be(new Size(983, 524));
        ShellViewModel.FitToWorkArea(new Size(1040, 720), new Size(2560, 1400)).Should().Be(new Size(1040, 720));
        ShellViewModel.FitToWorkArea(new Size(1040, 720), new Size(600, 400)).Should().Be(new Size(640, 480));
    }
}
