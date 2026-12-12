using FluentAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class ServiceControlPlannerTests {

    private static readonly ServiceHost Windows = new(UserConfigPlatform.Windows, @"C:\Windows\System32", @"C:\Users\u\AppData\Local\Programs\IAConector\IAConector.Api.exe", string.Empty);
    private static readonly ServiceHost Mac = new(UserConfigPlatform.MacOS, "/usr/bin", "/Users/u/Library/Application Support/IAConector/app/IAConector.Api", "/Users/u/Library/LaunchAgents/com.iaconector.agent.plist", 501);
    private static readonly ServiceHost Linux = new(UserConfigPlatform.Linux, "/usr/bin", "/home/u/.local/share/IAConector/app/IAConector.Api", "/home/u/.config/systemd/user/iaconector.service");

    [Fact]
    public void Windows_stop_disables_the_task_so_it_does_not_come_back_in_15_minutes() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Stop, Windows, autostartInstalled: true, runningProcessId: 4242);

        Commands(steps).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /DISABLE",
            "kill 4242");
    }

    [Fact]
    public void Windows_restart_enables_the_task_stops_the_running_bot_and_runs_the_task() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Restart, Windows, autostartInstalled: true, runningProcessId: 4242);

        Commands(steps).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /ENABLE",
            "kill 4242",
            @"C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
    }

    [Fact]
    public void Mac_restart_loads_the_agent_if_it_was_stopped_and_kickstarts_it() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Restart, Mac, autostartInstalled: true, runningProcessId: null);

        Commands(steps).Should().Equal(
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl kickstart -k gui/501/com.iaconector.agent");
        steps[0].Should().BeOfType<RunServiceStep>().Which.AllowFailure.Should().BeTrue();
    }

    [Fact]
    public void Mac_and_Linux_restart_first_stop_a_bot_started_by_hand_so_the_managed_one_gets_the_lock() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, Mac, autostartInstalled: true, runningProcessId: 77)).Should().Equal(
            "kill 77",
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl kickstart -k gui/501/com.iaconector.agent");
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, Linux, autostartInstalled: true, runningProcessId: 77)).Should().Equal(
            "kill 77",
            "systemctl --user restart iaconector.service");
    }

    [Fact]
    public void Mac_stop_unloads_the_agent_and_stops_a_bot_left_running() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Stop, Mac, autostartInstalled: true, runningProcessId: 77);

        Commands(steps).Should().Equal("/bin/launchctl bootout gui/501/com.iaconector.agent", "kill 77");
    }

    [Theory]
    [InlineData(ServiceAction.Restart, "systemctl --user restart iaconector.service")]
    [InlineData(ServiceAction.Stop, "systemctl --user stop iaconector.service")]
    public void Linux_uses_the_user_unit(ServiceAction action, string expected) {
        Commands(ServiceControlPlanner.Plan(action, Linux, autostartInstalled: true, runningProcessId: null)).Should().Equal(expected);
    }

    [Fact]
    public void Without_autostart_restart_stops_the_bot_and_starts_it_detached() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, Windows, autostartInstalled: false, runningProcessId: 10)).Should().Equal(
            "kill 10",
            @"start C:\Windows\System32\conhost.exe --headless C:\Users\u\AppData\Local\Programs\IAConector\IAConector.Api.exe");
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, Linux, autostartInstalled: false, runningProcessId: null)).Should().Equal(
            "start /bin/sh -c nohup \"$0\" >/dev/null 2>&1 & /home/u/.local/share/IAConector/app/IAConector.Api");
    }

    [Fact]
    public void Without_autostart_stop_with_nothing_running_does_nothing() {
        ServiceControlPlanner.Plan(ServiceAction.Stop, Linux, autostartInstalled: false, runningProcessId: null).Should().BeEmpty();
    }

    private static IEnumerable<string> Commands(IReadOnlyList<ServiceStep> steps) {
        return steps.Select(step => step switch {
            RunServiceStep run => string.Join(' ', [run.FileName, .. run.Arguments]),
            StopProcessStep stop => $"kill {stop.ProcessId}",
            StartDetachedStep start => string.Join(' ', ["start", start.FileName, .. start.Arguments]),
            _ => step.Description
        }).ToList();
    }
}
