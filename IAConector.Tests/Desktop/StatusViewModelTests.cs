using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Status;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class StatusViewModelTests {

    private readonly PanelHarness _panel = new();

    internal static BotStatusInfo RunningStatus(int pending = 2, LastErrorInfo? lastError = null) => new(
        "1.4.0", 4321, DateTimeOffset.UtcNow.AddMinutes(-75), 75 * 60,
        new TelegramStatusInfo(TelegramModes.Polling, true, DateTimeOffset.UtcNow.AddSeconds(-20)),
        new HerdrStatusInfo(true, true, 3, null),
        new ControllerStatusInfo(true, "Hermes", ControllerStates.Open),
        pending, true, lastError);

    private StatusViewModel Status => _panel.Status;

    [Fact]
    public async Task Refresh_shows_the_hero_and_the_cards_reported_by_the_bot() {
        _panel.Channel.Status = RunningStatus();

        await Status.RefreshAsync();

        Status.IsRunning.Should().BeTrue();
        Status.StateKind.Should().Be(StatusKind.Ok);
        Status.StateText.Should().Be("Funcionando");
        Status.Headline.Should().Be("El bot está funcionando");
        Status.Detail.Should().Be("Desde hace 1 h 15 min · v1.4.0");
        Status.Telegram.Should().Be("Conectado");
        Status.BotName.Should().Be("@MiConectorBot");
        Status.Owners.Should().Be("Erick");
        Status.Herdr.Should().Be("3 sesiones abiertas");
        Status.WorkspaceFolder.Should().Be("C:\\repos");
        Status.Controller.Should().Be("Activo");
        Status.ControllerDetail.Should().Be("«Hermes» tiene su pestaña abierta.");
        Status.PendingCount.Should().Be(2);
        Status.PendingText.Should().Be("2 personas esperan que las apruebes.");
        Status.HasLastError.Should().BeFalse();
        Status.ProcessSummary.Should().StartWith("4321 · desde ");
    }

    [Fact]
    public async Task Technical_details_show_autostart_and_the_supervisor() {
        _panel.Channel.Status = RunningStatus();
        _panel.Controller.State = new BotProcessState(true, 4321, 4100);
        _panel.Controller.Autostart = new AutostartStatus(true, false, false);

        await Status.RefreshAsync();

        Status.AutostartSummary.Should().Be("Activado");
        Status.SupervisorSummary.Should().Be("Corriendo (PID 4100)");
    }

    [Fact]
    public async Task Technical_details_say_when_autostart_is_paused_or_off_and_check_it_only_every_30_seconds() {
        _panel.Controller.Autostart = new AutostartStatus(true, true, false);
        await Status.RefreshAsync();
        Status.AutostartSummary.Should().Be("En pausa: vuelve cuando inicies el bot");
        Status.SupervisorSummary.Should().Be("No está corriendo");
        var reads = _panel.Controller.AutostartReads;

        _panel.Controller.Autostart = AutostartStatus.NotInstalled;
        await Status.RefreshAsync();
        _panel.Controller.AutostartReads.Should().Be(reads);

        _panel.Time.Advance(StatusViewModel.AutostartRefreshInterval);
        await Status.RefreshAsync();
        Status.AutostartSummary.Should().Be("Apagado (actívalo en Configuración)");
    }

    [Fact]
    public async Task The_last_error_says_how_long_ago_it_happened() {
        _panel.Channel.Status = RunningStatus(lastError: new LastErrorInfo(_panel.Time.GetUtcNow().AddMinutes(-12), "herdr no respondió al abrir la sesión «api»."));

        await Status.RefreshAsync();

        Status.HasLastError.Should().BeTrue();
        Status.LastErrorTitle.Should().Be("Último error · hace 12 min");
        Status.LastError.Should().Be("herdr no respondió al abrir la sesión «api».");
    }

    [Fact]
    public async Task Copying_the_last_error_uses_the_clipboard_and_confirms_with_a_toast() {
        _panel.Channel.Status = RunningStatus(lastError: new LastErrorInfo(_panel.Time.GetUtcNow(), "Falló algo."));
        await Status.RefreshAsync();

        await Status.CopyLastErrorCommand.ExecuteAsync(null);

        _panel.Links.Copied.Should().Equal("Falló algo.");
        _panel.Toasts.Shown.Select(t => t.Text).Should().Equal("Error copiado");
    }

    [Fact]
    public async Task A_refresh_requested_while_another_runs_waits_for_its_result() {
        _panel.Channel.Status = RunningStatus();
        _panel.Channel.StatusGate = new TaskCompletionSource();

        var first = Status.RefreshAsync();
        var second = Status.RefreshAsync();
        second.IsCompleted.Should().BeFalse();
        _panel.Channel.StatusGate.SetResult();
        await Task.WhenAll(first, second);

        _panel.Channel.Calls.Count(c => c == "status").Should().Be(1);
        Status.Loaded.Should().BeTrue();
        Status.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task The_ticker_refreshes_every_few_seconds_and_follows_the_bot_going_down() {
        _panel.Channel.Status = RunningStatus();
        await Status.RefreshAsync();

        _panel.Channel.Status = null;
        _panel.Ticker.Fire(StatusViewModel.RefreshInterval);
        await Task.Yield();

        _panel.Channel.Calls.Count(c => c == "status").Should().Be(2);
        Status.IsRunning.Should().BeFalse();
        Status.IsStopped.Should().BeTrue();
        Status.ShowsOffline.Should().BeTrue();
        Status.StateText.Should().Be("Detenido");
        Status.Headline.Should().Be("El bot está detenido");
        Status.Detail.Should().Be("Inícialo para ver el estado de Telegram y herdr.");
        Status.PendingCount.Should().Be(0);
        Status.StartCommand.CanExecute(null).Should().BeTrue();
        Status.AskStopCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_complete_configuration_it_says_what_is_missing_and_offers_the_wizard() {
        _panel.Settings.Overview = FakeSettingsReader.Complete with { Owners = [], ForumChatId = null };
        var asked = false;
        Status.SetupRequested += (_, _) => asked = true;

        await Status.RefreshAsync();
        Status.ContinueSetupCommand.Execute(null);

        Status.NeedsSetup.Should().BeTrue();
        Status.SetupMissingText.Should().Be("Te faltan tu usuario como dueño y el grupo con temas. El asistente retoma donde lo dejaste.");
        Status.Detail.Should().Be("Termina la configuración y después inícialo.");
        asked.Should().BeTrue();
    }

    [Fact]
    public async Task A_bot_holding_the_lock_but_not_answering_is_reported_with_its_PID_and_offers_a_restart() {
        _panel.Controller.State = new BotProcessState(true, 999);

        await Status.RefreshAsync();

        Status.StateKind.Should().Be(StatusKind.Error);
        Status.StateText.Should().Be("No responde");
        Status.Headline.Should().Be("El bot no responde");
        Status.Detail.Should().Contain("PID 999");
        Status.StartText.Should().Be("Reiniciar");
    }

    [Fact]
    public async Task Start_runs_the_same_restart_action_as_the_command_line_and_confirms_with_a_toast() {
        await Status.RefreshAsync();
        _panel.Controller.OnRun = _ => _panel.Channel.Status = RunningStatus();

        await Status.StartCommand.ExecuteAsync(null);

        _panel.Controller.Runs.Should().Equal(ServiceAction.Restart);
        _panel.Toasts.Shown.Select(t => t.Text).Should().Equal("Listo.");
        Status.ActionMessage.Should().BeNull();
        Status.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task Stop_asks_in_a_dialog_and_does_nothing_if_cancelled() {
        _panel.Channel.Status = RunningStatus();
        await Status.RefreshAsync();
        var dialogs = (FakeDialogs)_panel.Dialogs;
        dialogs.Answer = false;

        await Status.AskStopCommand.ExecuteAsync(null);

        _panel.Controller.Runs.Should().BeEmpty();
        dialogs.Asked.Should().ContainSingle();
        dialogs.Asked[0].Title.Should().Be("¿Detienes el bot?");
        dialogs.Asked[0].ConfirmText.Should().Be("Detener el bot");
        dialogs.Asked[0].IsDestructive.Should().BeTrue();

        dialogs.Answer = true;
        _panel.Controller.OnRun = _ => _panel.Channel.Status = null;
        await Status.AskStopCommand.ExecuteAsync(null);

        _panel.Controller.Runs.Should().Equal(ServiceAction.Stop);
        Status.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task A_failed_action_is_shown_as_an_error_in_the_page() {
        _panel.Controller.Result = new ServiceRunResult(false, "No encontré el programa iaconector.");
        await Status.RefreshAsync();

        await Status.StartCommand.ExecuteAsync(null);

        Status.ActionFailed.Should().BeTrue();
        Status.ActionMessage.Should().Be("No encontré el programa iaconector.");
        _panel.Toasts.Shown.Should().BeEmpty();

        Status.DismissActionCommand.Execute(null);
        Status.ActionMessage.Should().BeNull();
    }

    [Fact]
    public async Task Review_asks_the_shell_to_show_the_pending_people() {
        _panel.Channel.Status = RunningStatus();
        await Status.RefreshAsync();
        var asked = false;
        Status.ReviewRequested += (_, _) => asked = true;

        Status.ReviewPendingCommand.Execute(null);

        asked.Should().BeTrue();
    }

    [Fact]
    public void Open_log_opens_the_log_folder_when_there_is_no_log_yet() {
        Status.OpenLogCommand.Execute(null);

        _panel.Files.Opened.Should().Equal(Path.GetDirectoryName(_panel.Environment.Current.Locations.LogFile));
        Status.ConfigPath.Should().Be(_panel.Environment.Current.Locations.UserConfigFile);
    }

    [Fact]
    public void Open_folder_opens_the_folder_that_holds_a_file() {
        Status.OpenFolderCommand.Execute(Status.ConfigPath);

        _panel.Files.Opened.Should().Equal(Path.GetDirectoryName(Status.ConfigPath));
    }
}