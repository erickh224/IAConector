using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class ServiceControlPlannerTests {

    private static readonly ServiceHost _windows = new(UserConfigPlatform.Windows, @"C:\Windows\System32", @"C:\Users\u\AppData\Local\Programs\IAConector\iaconector.exe", string.Empty);
    private static readonly ServiceHost _mac = new(UserConfigPlatform.MacOS, "/usr/bin", "/Users/u/Library/Application Support/IAConector/app/iaconector", "/Users/u/Library/LaunchAgents/com.iaconector.agent.plist", 501);
    private static readonly ServiceHost _linux = new(UserConfigPlatform.Linux, "/usr/bin", "/home/u/.local/share/IAConector/app/iaconector", "/home/u/.config/systemd/user/iaconector.service");

    [Fact]
    public void Windows_stop_disables_the_task_so_it_does_not_come_back_in_15_minutes() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Stop, _windows, autostartInstalled: true, runningProcessId: 4242);

        Commands(steps).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /DISABLE",
            "kill 4242");
    }

    [Fact]
    public void Windows_restart_enables_the_task_stops_the_running_bot_and_runs_the_task() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Restart, _windows, autostartInstalled: true, runningProcessId: 4242);

        Commands(steps).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /ENABLE",
            "kill 4242",
            @"C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
    }

    [Fact]
    public void Mac_restart_loads_the_agent_if_it_was_stopped_and_kickstarts_it() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Restart, _mac, autostartInstalled: true, runningProcessId: null);

        Commands(steps).Should().Equal(
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl kickstart -k gui/501/com.iaconector.agent");
        steps[0].Should().BeOfType<RunServiceStep>().Which.AllowFailure.Should().BeTrue();
    }

    [Fact]
    public void Mac_and_Linux_restart_first_stop_a_bot_started_by_hand_so_the_managed_one_gets_the_lock() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _mac, autostartInstalled: true, runningProcessId: 77)).Should().Equal(
            "kill 77",
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl kickstart -k gui/501/com.iaconector.agent");
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _linux, autostartInstalled: true, runningProcessId: 77)).Should().Equal(
            "kill 77",
            "systemctl --user restart iaconector.service");
    }

    [Fact]
    public void Mac_stop_unloads_the_agent_and_stops_a_bot_left_running() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Stop, _mac, autostartInstalled: true, runningProcessId: 77);

        Commands(steps).Should().Equal("/bin/launchctl bootout gui/501/com.iaconector.agent", "kill 77");
    }

    [Theory]
    [InlineData(ServiceAction.Restart, "systemctl --user restart iaconector.service")]
    [InlineData(ServiceAction.Stop, "systemctl --user stop iaconector.service")]
    public void Linux_uses_the_user_unit(ServiceAction action, string expected) {
        Commands(ServiceControlPlanner.Plan(action, _linux, autostartInstalled: true, runningProcessId: null)).Should().Equal(expected);
    }

    [Fact]
    public void Without_autostart_restart_stops_the_bot_and_starts_it_detached() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _windows, autostartInstalled: false, runningProcessId: 10)).Should().Equal(
            "kill 10",
            @"start C:\Windows\System32\conhost.exe --headless C:\Users\u\AppData\Local\Programs\IAConector\iaconector.exe");
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _linux, autostartInstalled: false, runningProcessId: null)).Should().Equal(
            "start /bin/sh -c nohup \"$0\" >/dev/null 2>&1 & /home/u/.local/share/IAConector/app/iaconector");
    }

    [Fact]
    public void Without_autostart_stop_with_nothing_running_does_nothing() {
        ServiceControlPlanner.Plan(ServiceAction.Stop, _linux, autostartInstalled: false, runningProcessId: null).Should().BeEmpty();
    }

    [Fact]
    public void Windows_stop_ends_the_supervisor_before_the_bot_so_it_cannot_bring_it_back() {
        var steps = ServiceControlPlanner.Plan(ServiceAction.Stop, _windows, autostartInstalled: true, runningProcessId: 4242, supervisorProcessId: 4100);

        Commands(steps).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /DISABLE",
            "kill 4100",
            "kill 4242");
        steps[2].Description.Should().Be("Termino el supervisor (PID 4100) para que no vuelva a levantar el bot");
    }

    [Fact]
    public void Windows_restart_with_a_supervisor_replaces_both_and_runs_the_task_again() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _windows, autostartInstalled: true, runningProcessId: 4242, supervisorProcessId: 4100)).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /End /TN IAConector-app",
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /ENABLE",
            "kill 4100",
            "kill 4242",
            @"C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
    }

    [Fact]
    public void Without_autostart_stop_also_ends_a_supervisor_waiting_on_standby() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Stop, _linux, autostartInstalled: false, runningProcessId: null, supervisorProcessId: 900)).Should().Equal("kill 900");
    }

    [Fact]
    public void Without_autostart_restart_keeps_the_supervisor_if_one_was_running() {
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _windows, autostartInstalled: false, runningProcessId: 10, supervisorProcessId: 9)).Should().Equal(
            "kill 9",
            "kill 10",
            @"start C:\Windows\System32\conhost.exe --headless C:\Users\u\AppData\Local\Programs\IAConector\iaconector.exe run --supervised");
        Commands(ServiceControlPlanner.Plan(ServiceAction.Restart, _linux, autostartInstalled: false, runningProcessId: null, supervisorProcessId: 9)).Should().Equal(
            "kill 9",
            "start /bin/sh -c nohup \"$0\" \"$@\" >/dev/null 2>&1 & /home/u/.local/share/IAConector/app/iaconector run --supervised");
    }

    [Fact]
    public void Resuming_after_an_update_with_autostart_only_enables_and_runs_the_task() {
        Commands(ServiceControlPlanner.PlanResume(BotRunMode.Autostart, _windows)).Should().Equal(
            @"C:\Windows\System32\schtasks.exe /Change /TN IAConector-app /ENABLE",
            @"C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
        Commands(ServiceControlPlanner.PlanResume(BotRunMode.Autostart, _mac)).Should().Equal(
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl kickstart -k gui/501/com.iaconector.agent");
        Commands(ServiceControlPlanner.PlanResume(BotRunMode.Autostart, _linux)).Should().Equal("systemctl --user restart iaconector.service");
    }

    [Fact]
    public void Resuming_after_an_update_without_autostart_launches_what_was_running_and_never_stops_anything() {
        Commands(ServiceControlPlanner.PlanResume(BotRunMode.Supervisor, _windows)).Should().Equal(
            @"start C:\Windows\System32\conhost.exe --headless C:\Users\u\AppData\Local\Programs\IAConector\iaconector.exe run --supervised");
        Commands(ServiceControlPlanner.PlanResume(BotRunMode.Bot, _windows)).Should().Equal(
            @"start C:\Windows\System32\conhost.exe --headless C:\Users\u\AppData\Local\Programs\IAConector\iaconector.exe");
        ServiceControlPlanner.PlanResume(BotRunMode.NotRunning, _windows).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, false, true, BotRunMode.NotRunning)]
    [InlineData(true, true, true, BotRunMode.Autostart)]
    [InlineData(false, true, true, BotRunMode.Autostart)]
    [InlineData(true, true, false, BotRunMode.Supervisor)]
    [InlineData(true, false, false, BotRunMode.Bot)]
    public void The_run_mode_says_how_to_bring_the_bot_back(bool bot, bool supervisor, bool autostart, BotRunMode expected) {
        BotRunModes.Detect(bot, supervisor, autostart).Should().Be(expected);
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