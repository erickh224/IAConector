using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Settings;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Tests.Desktop;

public sealed class UpdateCoordinatorTests : IDisposable {

    private static readonly AvailableUpdate _update = new("1.3.0");
    private readonly List<string> _journal = [];
    private readonly FakeAppUpdater _updater = new();
    private readonly FakeServiceController _controller = new();
    private readonly FakeResumeStore _resume = new();
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "iaconector-tests", "update-resume", Guid.NewGuid().ToString("N"));

    public UpdateCoordinatorTests() {
        _updater.Journal = _journal;
        _controller.Journal = _journal;
        _resume.Journal = _journal;
    }

    private UpdateCoordinator Coordinator => new(_updater, _controller, _resume);

    public void Dispose() {
        if(Directory.Exists(_temp)) {
            Directory.Delete(_temp, true);
        }
    }

    [Theory]
    [InlineData(BotRunMode.Autostart)]
    [InlineData(BotRunMode.Supervisor)]
    [InlineData(BotRunMode.Bot)]
    public async Task An_update_downloads_first_then_stops_the_bot_applies_and_the_new_app_starts_it_the_same_way(BotRunMode mode) {
        _controller.RunMode = mode;

        var result = await Coordinator.UpdateAsync(_update, _ => { });
        var resumed = await Coordinator.ResumeAfterUpdateAsync();

        result.Succeeded.Should().BeTrue();
        resumed!.Succeeded.Should().BeTrue();
        _journal.Should().Equal("descargar:1.3.0", $"modo:{mode}", $"guardar:{mode}", "servicio:Stop", "aplicar:1.3.0", $"arrancar:{mode}");
        _controller.Runs.Should().Equal(ServiceAction.Stop);
    }

    [Fact]
    public async Task A_bot_that_was_not_running_is_not_stopped_nor_started_after_the_update() {
        await Coordinator.UpdateAsync(_update, _ => { });
        var resumed = await Coordinator.ResumeAfterUpdateAsync();

        resumed.Should().BeNull();
        _journal.Should().Equal("descargar:1.3.0", "modo:NotRunning", "guardar:NotRunning", "aplicar:1.3.0");
    }

    [Fact]
    public async Task If_the_bot_cannot_be_stopped_nothing_is_applied_and_nothing_is_left_to_resume() {
        _controller.RunMode = BotRunMode.Autostart;
        _controller.Result = new ServiceRunResult(false, "Termino el bot: no se pudo.");

        var result = await Coordinator.UpdateAsync(_update, _ => { });

        result.Succeeded.Should().BeFalse();
        result.Message.Should().Contain("no actualicé nada").And.Contain("Termino el bot: no se pudo.");
        _journal.Should().NotContain("aplicar:1.3.0");
        _resume.Saved.Should().BeNull();
        (await Coordinator.ResumeAfterUpdateAsync()).Should().BeNull();
    }

    [Fact]
    public async Task If_applying_fails_the_bot_is_started_again_right_away() {
        _controller.RunMode = BotRunMode.Supervisor;
        _updater.ApplyFailure = new IOException("La carpeta current está en uso.");

        var result = await Coordinator.UpdateAsync(_update, _ => { });

        result.Succeeded.Should().BeFalse();
        result.Message.Should().Contain("La carpeta current está en uso.");
        _journal.Should().EndWith(["servicio:Stop", "aplicar:1.3.0", "arrancar:Supervisor"]);
        _resume.Saved.Should().BeNull();
    }

    [Fact]
    public async Task If_velopack_cannot_launch_the_updater_the_bot_is_started_again_right_away() {
        _controller.RunMode = BotRunMode.Autostart;
        _updater.ApplyFailure = new Exception("Failed to launch process.");

        var result = await Coordinator.UpdateAsync(_update, _ => { });

        result.Succeeded.Should().BeFalse();
        result.Message.Should().Contain("Failed to launch process.");
        _journal.Should().EndWith(["servicio:Stop", "aplicar:1.3.0", "arrancar:Autostart"]);
        _resume.Saved.Should().BeNull();
    }

    [Fact]
    public async Task A_download_rejected_by_velopack_is_shown_and_the_bot_is_never_stopped() {
        _updater.Available = _update;
        _updater.DownloadFailure = new Exception(@"The file 'C:\feed\IAConectorApp-1.3.0-full.nupkg' does not exist. The packages directory is invalid.");
        _controller.RunMode = BotRunMode.Bot;
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        await page.CheckCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);

        page.State.Should().Be(UpdateState.Failed);
        page.Problem.Should().StartWith("No pude descargar la actualización:").And.Contain("The packages directory is invalid.");
        _journal.Should().NotContain("servicio:Stop");
        page.CheckCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_feed_velopack_cannot_read_is_an_error_with_a_retry() {
        _updater.CheckFailure = new Exception("Unexpected character in releases.win.json.");
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        await page.CheckCommand.ExecuteAsync(null);

        page.State.Should().Be(UpdateState.Failed);
        page.Problem.Should().Contain("Unexpected character in releases.win.json.");
    }

    [Fact]
    public async Task The_download_progress_reaches_the_caller() {
        var seen = new List<int>();

        await Coordinator.UpdateAsync(_update, seen.Add);

        seen.Should().Equal(40, 100);
    }

    [Fact]
    public void The_resume_marker_is_read_once_and_survives_a_broken_file() {
        var store = new UpdateResumeStore(_temp);

        store.Save(BotRunMode.Autostart);

        File.Exists(Path.Combine(_temp, UpdateResumeStore.FileName)).Should().BeTrue();
        store.Take().Should().Be(BotRunMode.Autostart);
        store.Take().Should().BeNull();
        File.WriteAllText(Path.Combine(_temp, UpdateResumeStore.FileName), "{ no es json");
        store.Take().Should().BeNull();
        File.Exists(Path.Combine(_temp, UpdateResumeStore.FileName)).Should().BeFalse();
    }

    [Fact]
    public void A_copy_run_without_the_installer_cannot_check_for_updates() {
        _updater.Installation = new InstallInfo(false, "1.0.0-202612131200", null);

        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        page.State.Should().Be(UpdateState.NotInstalled);
        page.InstalledVersion.Should().Be("1.0.0-202612131200 (sin instalador)");
        page.CheckCommand.CanExecute(null).Should().BeFalse();
        page.ShowsNotInstalled.Should().BeTrue();
    }

    [Fact]
    public async Task Checking_with_nothing_new_says_you_are_up_to_date() {
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        page.State.Should().Be(UpdateState.Idle);
        page.InstalledVersion.Should().Be("1.2.0");
        await page.CheckCommand.ExecuteAsync(null);

        page.State.Should().Be(UpdateState.UpToDate);
        page.StatusText.Should().Be("Tienes la última versión.");
        page.ShowsApply.Should().BeFalse();
    }

    [Fact]
    public async Task An_available_update_downloads_with_progress_and_applies_with_a_restart() {
        var toasts = new FakeToasts();
        _updater.Available = _update;
        _updater.DownloadGate = new TaskCompletionSource();
        var page = new UpdatesViewModel(Coordinator, toasts, []);

        await page.CheckCommand.ExecuteAsync(null);
        page.State.Should().Be(UpdateState.Available);
        page.StatusText.Should().Be("Hay una versión nueva: 1.3.0.");
        page.ApplyCommand.CanExecute(null).Should().BeTrue();

        var applying = page.ApplyCommand.ExecuteAsync(null);
        page.State.Should().Be(UpdateState.Downloading);
        page.Progress.Should().Be(40);
        page.StatusText.Should().Be("Descargando la versión 1.3.0… 40 %");
        page.CheckCommand.CanExecute(null).Should().BeFalse();
        _updater.DownloadGate.SetResult();
        await applying;

        page.State.Should().Be(UpdateState.Applying);
        _journal.Should().Contain("aplicar:1.3.0");
        toasts.Shown.Should().ContainSingle().Which.Text.Should().Contain("1.3.0");
    }

    [Fact]
    public async Task A_missing_feed_folder_is_an_error_with_a_retry() {
        _updater.CheckFailure = new UpdateFeedMissingException(@"C:\Users\ana\IAConector-actualizaciones");
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        await page.CheckCommand.ExecuteAsync(null);

        page.State.Should().Be(UpdateState.Failed);
        page.Problem.Should().StartWith(@"No encontré la carpeta de actualizaciones C:\Users\ana\IAConector-actualizaciones.").And.Contain(UpdateFeed.SourceKey);
        page.CheckCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_failed_stop_shows_why_and_keeps_the_app_open() {
        _updater.Available = _update;
        _controller.RunMode = BotRunMode.Bot;
        _controller.Result = new ServiceRunResult(false, "Sigue corriendo después de 15 s.");
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), []);

        await page.CheckCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);

        page.State.Should().Be(UpdateState.Failed);
        page.Problem.Should().Contain("Sigue corriendo después de 15 s.");
        _journal.Should().NotContain("aplicar:1.3.0");
    }

    [Fact]
    public void Data_inside_the_install_root_is_flagged() {
        var page = new UpdatesViewModel(Coordinator, new FakeToasts(), [@"C:\Users\ana\AppData\Local\IAConector"]);

        page.DataAtRisk.Should().Contain(@"C:\Users\ana\AppData\Local\IAConector").And.Contain("Desinstalarlo los borraría");
    }
}