using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class StatusViewModelTests {

    private readonly FakeBotChannel _channel = new();
    private readonly FakeServiceController _controller = new();
    private readonly FakeEnvironment _environment = new();
    private readonly FakeLauncher _launcher = new();
    private readonly ManualTicker _ticker = new();

    internal static BotStatusInfo RunningStatus(int pending = 2) => new(
        "1.4.0", 4321, DateTimeOffset.UtcNow.AddMinutes(-75), 75 * 60,
        new TelegramStatusInfo(TelegramModes.Disabled, null, null),
        new HerdrStatusInfo(true, true, 3, null),
        new ControllerStatusInfo(true, "Hermes", ControllerStates.Open),
        pending, true, null);

    private StatusViewModel Create() => new(_channel, _controller, _environment, _launcher, _ticker);

    [Fact]
    public async Task Refresh_shows_the_status_reported_by_the_bot() {
        _channel.Status = RunningStatus();
        var status = Create();

        await status.RefreshAsync();

        status.IsRunning.Should().BeTrue();
        status.Headline.Should().Be("El bot está corriendo");
        status.Version.Should().Be("1.4.0");
        status.ProcessSummary.Should().StartWith("PID 4321, corriendo hace 1 h 15 min");
        status.Herdr.Should().Be("responde, 3 sesiones");
        status.Controller.Should().Be("«Hermes» abierto");
        status.PendingRequests.Should().Be("2");
        status.LastError.Should().Be("ninguno desde que arrancó");
    }

    [Fact]
    public async Task A_refresh_requested_while_another_runs_waits_for_its_result() {
        _channel.Status = RunningStatus();
        _channel.StatusGate = new TaskCompletionSource();
        var status = Create();

        var first = status.RefreshAsync();
        var second = status.RefreshAsync();
        second.IsCompleted.Should().BeFalse();
        _channel.StatusGate.SetResult();
        await Task.WhenAll(first, second);

        _channel.Calls.Count(c => c == "status").Should().Be(1);
        status.Loaded.Should().BeTrue();
        status.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task The_ticker_refreshes_every_few_seconds_and_follows_the_bot_going_down() {
        _channel.Status = RunningStatus();
        var status = Create();
        await status.RefreshAsync();

        _channel.Status = null;
        _ticker.Fire(StatusViewModel.RefreshInterval);
        await Task.Yield();

        _channel.Calls.Count(c => c == "status").Should().Be(2);
        status.IsRunning.Should().BeFalse();
        status.IsStopped.Should().BeTrue();
        status.Headline.Should().Be("El bot no está corriendo");
        status.Version.Should().BeEmpty();
        status.StartCommand.CanExecute(null).Should().BeTrue();
        status.AskStopCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Without_configuration_it_offers_the_setup() {
        _environment.Current = new FakeEnvironment(hasBotToken: false).Current;
        var status = Create();
        var asked = false;
        status.SetupRequested += (_, _) => asked = true;

        await status.RefreshAsync();
        status.OpenSetupCommand.Execute(null);

        status.NeedsSetup.Should().BeTrue();
        status.Detail.Should().Contain("Todavía no está configurado");
        asked.Should().BeTrue();
    }

    [Fact]
    public async Task A_bot_holding_the_lock_but_not_answering_is_reported_with_its_PID() {
        _controller.State = new BotProcessState(true, 999);
        var status = Create();

        await status.RefreshAsync();

        status.Headline.Should().Be("El bot no responde");
        status.Detail.Should().Contain("PID 999");
    }

    [Fact]
    public async Task Start_runs_the_same_restart_action_as_the_command_line() {
        var status = Create();
        await status.RefreshAsync();
        _controller.OnRun = _ => _channel.Status = RunningStatus();

        await status.StartCommand.ExecuteAsync(null);

        _controller.Runs.Should().Equal(ServiceAction.Restart);
        status.ActionMessage.Should().Be("Listo.");
        status.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task Stop_asks_for_confirmation_first() {
        _channel.Status = RunningStatus();
        var status = Create();
        await status.RefreshAsync();

        status.AskStopCommand.Execute(null);
        _controller.Runs.Should().BeEmpty();
        status.ConfirmingStop.Should().BeTrue();

        status.CancelStopCommand.Execute(null);
        status.ConfirmingStop.Should().BeFalse();
        _controller.Runs.Should().BeEmpty();

        status.AskStopCommand.Execute(null);
        _controller.OnRun = _ => _channel.Status = null;
        await status.ConfirmStopCommand.ExecuteAsync(null);

        _controller.Runs.Should().Equal(ServiceAction.Stop);
        status.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task A_failed_action_is_shown_as_an_error() {
        _controller.Result = new ServiceRunResult(false, "No encontré el programa iaconector.");
        var status = Create();
        await status.RefreshAsync();

        await status.StartCommand.ExecuteAsync(null);

        status.ActionFailed.Should().BeTrue();
        status.ActionMessage.Should().Be("No encontré el programa iaconector.");
    }

    [Fact]
    public void Open_log_opens_the_log_folder_when_there_is_no_log_yet() {
        var status = Create();

        status.OpenLogCommand.Execute(null);

        _launcher.Opened.Should().Equal(Path.GetDirectoryName(_environment.Current.Locations.LogFile));
        status.ConfigPath.Should().Be(_environment.Current.Locations.UserConfigFile);
    }
}