using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ToolInstallConsentTests : IDisposable {

    private readonly FakeSetupService _setup = new();
    private readonly FakeToolInstaller _installer = new();
    private readonly FakeLinks _links = new();
    private readonly OnboardingViewModel _flow;

    public ToolInstallConsentTests() {
        _setup.Snapshot = _setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: false, claude: false) };
        _flow = DesktopTestFactory.Onboarding(new FakeBotChannel(), new AdminSessionStore(TimeProvider.System), new ManualTicker(), _setup, links: _links, installer: _installer);
    }

    private WelcomeStepViewModel Welcome => _flow.Welcome;

    public void Dispose() {
        _flow.Dispose();
    }

    [Fact]
    public void The_official_commands_are_the_ones_from_each_tools_documentation() {
        var system = @"C:\Windows\System32";
        var claude = ToolInstallPlans.For("claude", UserConfigPlatform.Windows, system)!;
        var herdr = ToolInstallPlans.For("herdr", UserConfigPlatform.Windows, system)!;

        claude.FileName.Should().Be(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe");
        claude.Arguments.Should().Equal("-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", "irm https://claude.ai/install.ps1 | iex");
        claude.CommandLine.Should().Be("powershell -NoProfile -ExecutionPolicy Bypass -Command \"irm https://claude.ai/install.ps1 | iex\"");
        claude.SourceUrl.Should().Be("https://code.claude.com/docs/en/setup");
        herdr.Arguments.Should().Equal("-ExecutionPolicy", "Bypass", "-c", "irm https://herdr.dev/install.ps1 | iex");
        herdr.CommandLine.Should().Be("powershell -ExecutionPolicy Bypass -c \"irm https://herdr.dev/install.ps1 | iex\"");
        herdr.SourceUrl.Should().Be("https://herdr.dev/tui/docs/install/");
        ToolInstallPlans.For("claude", UserConfigPlatform.Linux, "/usr/bin")!.CommandLine.Should().Be("curl -fsSL https://claude.ai/install.sh | bash");
        ToolInstallPlans.For("herdr", UserConfigPlatform.MacOS, "/usr/bin")!.CommandLine.Should().Be("curl -fsSL https://herdr.dev/install.sh | sh");
        ToolInstallPlans.For("git", UserConfigPlatform.Windows, system).Should().BeNull();
    }

    [Fact]
    public async Task Asking_to_install_only_shows_the_command_and_runs_nothing() {
        await _flow.BeginAsync();
        var claude = Welcome.Tools.Single(t => t.Tool == "claude");

        claude.CanInstall.Should().BeTrue();
        Welcome.AskInstallCommand.Execute(claude);

        Welcome.HasPendingInstall.Should().BeTrue();
        Welcome.PendingInstallTitle.Should().Be("¿Instalar Claude Code?");
        Welcome.PendingInstall!.CommandLine.Should().Be(ToolInstallPlans.ForCurrentSystem("claude")!.CommandLine);
        _installer.Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task The_command_can_be_copied_exactly_as_shown() {
        await _flow.BeginAsync();
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "herdr"));

        await Welcome.CopyInstallCommandCommand.ExecuteAsync(null);

        _links.Copied.Should().Equal(Welcome.PendingInstall!.CommandLine);
        _installer.Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancelling_never_runs_the_installer() {
        await _flow.BeginAsync();
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "herdr"));

        Welcome.CancelInstallCommand.Execute(null);

        Welcome.HasPendingInstall.Should().BeFalse();
        Welcome.ConfirmInstallCommand.CanExecute(null).Should().BeFalse();
        _installer.Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task Confirming_runs_exactly_the_command_shown_and_detects_the_tool_again() {
        await _flow.BeginAsync();
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "herdr"));
        var shown = Welcome.PendingInstall;
        _installer.OnRun = _ => _setup.Snapshot = _setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: true, claude: false) };

        await Welcome.ConfirmInstallCommand.ExecuteAsync(null);

        _installer.Ran.Should().ContainSingle().Which.Should().BeSameAs(shown);
        Welcome.Tools.Single(t => t.Tool == "herdr").State.Should().Be(ChecklistState.Done);
        Welcome.Tools.Single(t => t.Tool == "herdr").CanInstall.Should().BeFalse();
        Welcome.InstallDone.Should().Be("Listo: herdr quedó instalado.");
        Welcome.InstallProblem.Should().BeNull();
        Welcome.IsInstalling.Should().BeFalse();
    }

    [Fact]
    public async Task While_installing_another_install_cannot_start() {
        await _flow.BeginAsync();
        _installer.Gate = new TaskCompletionSource();
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "claude"));

        var running = Welcome.ConfirmInstallCommand.ExecuteAsync(null);

        Welcome.IsInstalling.Should().BeTrue();
        Welcome.InstallingText.Should().Be("Instalando Claude Code… puede tardar unos minutos.");
        Welcome.AskInstallCommand.CanExecute(Welcome.Tools.Single(t => t.Tool == "herdr")).Should().BeFalse();
        _installer.Gate.SetResult();
        await running;
        _installer.Ran.Should().ContainSingle();
    }

    [Fact]
    public async Task A_failed_install_shows_the_end_of_its_output() {
        await _flow.BeginAsync();
        _installer.Result = new CommandResult(1, "Descargando…\nError: 403 Forbidden\n");
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "claude"));

        await Welcome.ConfirmInstallCommand.ExecuteAsync(null);

        Welcome.InstallProblem.Should().Be("La instalación de Claude Code falló (código 1). Descargando… Error: 403 Forbidden");
        Welcome.InstallDone.Should().BeNull();
    }

    [Fact]
    public async Task A_successful_install_that_is_still_not_on_the_path_says_so_with_the_official_link() {
        await _flow.BeginAsync();
        Welcome.AskInstallCommand.Execute(Welcome.Tools.Single(t => t.Tool == "claude"));

        await Welcome.ConfirmInstallCommand.ExecuteAsync(null);

        Welcome.InstallProblem.Should().Contain("no encuentro Claude Code en el PATH").And.Contain(ToolInstallPlans.ClaudeDocsUrl);
    }

    [Fact]
    public async Task A_tool_already_installed_offers_no_install() {
        _setup.Snapshot = _setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: true, claude: true) };

        await _flow.BeginAsync();

        Welcome.Tools.Should().OnlyContain(t => !t.CanInstall && !t.HasHelp);
    }
}