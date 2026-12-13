using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AutostartStatusReaderTests {

    private static readonly string _supervisedTask = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(@"C:\Programs\IAConector\iaconector.exe", @"C:\Windows\System32", "S-1", new DateTime(2026, 12, 13)));

    [Fact]
    public void A_missing_task_is_not_installed() {
        AutostartStatusReader.FromWindowsTaskQuery(new CommandResult(1, "ERROR: El sistema no puede encontrar el archivo especificado.")).Should().Be(AutostartStatus.NotInstalled);
    }

    [Fact]
    public void An_enabled_task_that_runs_the_supervisor_is_active() {
        var status = AutostartStatusReader.FromWindowsTaskQuery(new CommandResult(0, _supervisedTask));

        status.Should().Be(new AutostartStatus(true, false, false));
        status.Active.Should().BeTrue();
    }

    [Fact]
    public void A_task_disabled_by_stop_is_paused_even_though_its_triggers_are_enabled() {
        var disabled = _supervisedTask.Replace("<ExecutionTimeLimit>", "<Enabled>false</Enabled>\r\n    <ExecutionTimeLimit>", StringComparison.Ordinal);

        var status = AutostartStatusReader.FromWindowsTaskQuery(new CommandResult(0, disabled));

        status.Should().Be(new AutostartStatus(true, true, false));
        status.Active.Should().BeFalse();
    }

    [Fact]
    public void A_task_from_the_old_installer_that_runs_the_bot_directly_is_outdated() {
        var old = _supervisedTask.Replace(" run --supervised", string.Empty, StringComparison.Ordinal);

        AutostartStatusReader.FromWindowsTaskQuery(new CommandResult(0, old)).Outdated.Should().BeTrue();
    }

    [Theory]
    [InlineData("active\n", false)]
    [InlineData("activating\n", false)]
    [InlineData("inactive\n", true)]
    [InlineData("failed\n", true)]
    public void A_systemd_unit_is_paused_while_it_is_stopped(string activeState, bool paused) {
        AutostartStatusReader.FromSystemdActiveState(new CommandResult(0, activeState)).Should().Be(new AutostartStatus(true, paused, false));
    }
}