using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AutostartPlannerTests {

    private const string _temp = @"C:\Temp\iaconector-autostart.xml";
    private static readonly DateTime _now = new(2026, 12, 13, 9, 30, 0);
    private static readonly ServiceHost _windows = new(UserConfigPlatform.Windows, @"C:\Windows\System32", @"C:\Users\Ana Pérez\AppData\Local\Programs\IAConector\iaconector.exe", string.Empty);
    private static readonly ServiceHost _mac = new(UserConfigPlatform.MacOS, "/usr/bin", "/Users/u/Library/Application Support/IAConector/app/iaconector", "/Users/u/Library/LaunchAgents/com.iaconector.agent.plist", 501);
    private static readonly ServiceHost _linux = new(UserConfigPlatform.Linux, "/usr/bin", "/home/u/.local/share/IAConector/app/iaconector", "/home/u/.config/systemd/user/iaconector.service");

    [Fact]
    public void Windows_on_registers_the_task_from_a_utf16_file_cleans_it_up_and_starts_it() {
        var steps = AutostartPlanner.Plan(AutostartAction.On, Request(_windows));

        Commands(steps).Should().Equal(
            $"write {_temp}",
            @"C:\Windows\System32\schtasks.exe /Create /TN IAConector-app /XML C:\Temp\iaconector-autostart.xml /F",
            $"delete {_temp}",
            @"C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
        var write = steps[0].Should().BeOfType<WriteFileStep>().Subject;
        write.WindowsTaskEncoding.Should().BeTrue();
        write.Content.Should().Contain("run --supervised").And.Contain("S-1-5-21-9");
    }

    [Fact]
    public void Windows_off_deletes_the_task_and_ends_only_the_supervisor_so_the_bot_keeps_running() {
        var steps = AutostartPlanner.Plan(AutostartAction.Off, Request(_windows, bot: 4242, supervisor: 4100));

        Commands(steps).Should().Equal(@"C:\Windows\System32\schtasks.exe /Delete /TN IAConector-app /F", "kill-only 4100");
    }

    [Fact]
    public void Mac_on_writes_the_agent_and_reloads_it_like_the_installer() {
        var steps = AutostartPlanner.Plan(AutostartAction.On, Request(_mac));

        Commands(steps).Should().Equal(
            "write /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "/bin/launchctl bootout gui/501/com.iaconector.agent",
            "/bin/launchctl bootstrap gui/501 /Users/u/Library/LaunchAgents/com.iaconector.agent.plist");
        steps[1].Should().BeOfType<RunServiceStep>().Which.AllowFailure.Should().BeTrue();
        steps[0].Should().BeOfType<WriteFileStep>().Which.Content.Should().Contain("<string>/usr/local/bin:/usr/bin</string>");
    }

    [Fact]
    public void Mac_off_unloads_and_removes_the_agent_and_starts_a_bot_that_was_running_on_its_own() {
        var steps = AutostartPlanner.Plan(AutostartAction.Off, Request(_mac, bot: 77));

        Commands(steps).Should().Equal(
            "/bin/launchctl bootout gui/501/com.iaconector.agent",
            "delete /Users/u/Library/LaunchAgents/com.iaconector.agent.plist",
            "kill 77",
            "start /bin/sh -c nohup \"$0\" >/dev/null 2>&1 & /Users/u/Library/Application Support/IAConector/app/iaconector");
    }

    [Fact]
    public void Linux_on_writes_the_unit_enables_it_and_restarts_it_like_the_installer() {
        Commands(AutostartPlanner.Plan(AutostartAction.On, Request(_linux))).Should().Equal(
            "write /home/u/.config/systemd/user/iaconector.service",
            "systemctl --user daemon-reload",
            "systemctl --user enable iaconector.service",
            "systemctl --user restart iaconector.service");
    }

    [Fact]
    public void Linux_off_disables_and_removes_the_unit_and_leaves_nothing_running_if_nothing_was() {
        Commands(AutostartPlanner.Plan(AutostartAction.Off, Request(_linux))).Should().Equal(
            "systemctl --user disable --now iaconector.service",
            "delete /home/u/.config/systemd/user/iaconector.service",
            "systemctl --user daemon-reload");
    }

    internal static AutostartRequest Request(ServiceHost host, int? bot = null, int? supervisor = null) {
        return new AutostartRequest(host, "S-1-5-21-9", _now, "/usr/local/bin:/usr/bin", _temp, bot, supervisor);
    }

    internal static List<string> Commands(IReadOnlyList<ServiceStep> steps) {
        return steps.Select(step => step switch {
            RunServiceStep run => string.Join(' ', [run.FileName, .. run.Arguments]),
            StopProcessStep { EntireTree: false } stop => $"kill-only {stop.ProcessId}",
            StopProcessStep stop => $"kill {stop.ProcessId}",
            StartDetachedStep start => string.Join(' ', ["start", start.FileName, .. start.Arguments]),
            WriteFileStep write => $"write {write.FilePath}",
            DeleteFileStep delete => $"delete {delete.FilePath}",
            _ => step.Description
        }).ToList();
    }
}