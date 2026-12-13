using System.Xml;
using System.Xml.Linq;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AutostartDefinitionsTests {

    private static readonly XNamespace _task = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const string _awkwardWindowsExe = @"C:\Users\Ana & Luis 'test'\AppData\Local\Programs\IAConector <dev>\iaconector.exe";
    private const string _sid = "S-1-5-21-1-2-3-1001";

    [Fact]
    public void The_windows_task_keeps_the_installer_triggers_and_the_15_minute_backstop() {
        var xml = Task();

        var triggers = xml.Root!.Element(_task + "Triggers")!;
        triggers.Element(_task + "LogonTrigger")!.Element(_task + "UserId")!.Value.Should().Be(_sid);
        triggers.Element(_task + "SessionStateChangeTrigger")!.Element(_task + "StateChange")!.Value.Should().Be("SessionUnlock");
        var repeat = triggers.Element(_task + "TimeTrigger")!;
        repeat.Element(_task + "StartBoundary")!.Value.Should().Be("2026-12-13T09:30:00");
        repeat.Element(_task + "Repetition")!.Element(_task + "Interval")!.Value.Should().Be("PT15M");
        var wake = triggers.Element(_task + "EventTrigger")!.Element(_task + "Subscription")!.Value;
        wake.Should().Contain("Microsoft-Windows-Power-Troubleshooter").And.Contain("EventID=1]").And.Contain("EventID=507]");
        XDocument.Parse(wake).Root!.Name.LocalName.Should().Be("QueryList");
    }

    [Fact]
    public void The_windows_task_runs_one_hidden_instance_forever_and_retries_on_failure() {
        var settings = Task().Root!.Element(_task + "Settings")!;

        settings.Element(_task + "MultipleInstancesPolicy")!.Value.Should().Be("IgnoreNew");
        settings.Element(_task + "ExecutionTimeLimit")!.Value.Should().Be("PT0S");
        settings.Element(_task + "StartWhenAvailable")!.Value.Should().Be("true");
        settings.Element(_task + "RestartOnFailure")!.Element(_task + "Count")!.Value.Should().Be("3");
        settings.Element(_task + "RestartOnFailure")!.Element(_task + "Interval")!.Value.Should().Be("PT1M");
        settings.Element(_task + "Enabled").Should().BeNull();
        Task().Root!.Element(_task + "Principals")!.Element(_task + "Principal")!.Element(_task + "LogonType")!.Value.Should().Be("InteractiveToken");
    }

    [Fact]
    public void The_windows_task_action_runs_the_supervisor_without_a_window_and_survives_awkward_paths() {
        var raw = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(_awkwardWindowsExe, @"C:\Windows\System32", _sid, new DateTime(2026, 12, 13, 9, 30, 0)));
        var exec = XDocument.Parse(raw).Root!.Element(_task + "Actions")!.Element(_task + "Exec")!;

        exec.Element(_task + "Command")!.Value.Should().Be(@"C:\Windows\System32\conhost.exe");
        exec.Element(_task + "Arguments")!.Value.Should().Be($"--headless \"{_awkwardWindowsExe}\" run --supervised");
        exec.Element(_task + "WorkingDirectory")!.Value.Should().Be(@"C:\Users\Ana & Luis 'test'\AppData\Local\Programs\IAConector <dev>");
        raw.Should().Contain("Ana &amp; Luis").And.Contain("&lt;dev&gt;").And.NotContain("Ana & Luis");
        raw.Should().StartWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
    }

    [Fact]
    public void The_windows_task_file_is_written_as_utf16_with_a_byte_order_mark_like_the_declaration_says() {
        AutostartDefinitions.WindowsTaskEncoding.GetPreamble().Should().Equal(0xFF, 0xFE);
    }

    [Fact]
    public void The_launchd_agent_matches_the_installer_and_escapes_the_paths() {
        var plist = AutostartDefinitions.LaunchdPlist(new UnixAgentDefinition("/Users/ana & luis/IAConector <app>/iaconector", "/opt/homebrew/bin:/usr/bin"));
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore };
        using var reader = XmlReader.Create(new StringReader(plist), settings);
        var dict = XDocument.Load(reader).Root!.Element("dict")!.Elements().ToList();

        Value(dict, "Label").Should().Be("com.iaconector.agent");
        dict[dict.FindIndex(e => e.Value == "ProgramArguments") + 1].Elements("string").Select(e => e.Value).Should().Equal("/Users/ana & luis/IAConector <app>/iaconector");
        Value(dict, "WorkingDirectory").Should().Be("/Users/ana & luis/IAConector <app>");
        dict[dict.FindIndex(e => e.Value == "KeepAlive") + 1].Name.LocalName.Should().Be("true");
        dict[dict.FindIndex(e => e.Value == "RunAtLoad") + 1].Name.LocalName.Should().Be("true");
        Value(dict, "ThrottleInterval").Should().Be("30");
        plist.Should().Contain("<key>PATH</key><string>/opt/homebrew/bin:/usr/bin</string>").And.NotContain("\r");
    }

    [Fact]
    public void The_systemd_unit_matches_the_installer_and_quotes_paths_systemd_style() {
        var unit = AutostartDefinitions.SystemdUnit(new UnixAgentDefinition("/home/ana/mis \"apps\"/100%/$HOME/iaconector", "/usr/local/bin:/usr/bin"));
        var lines = unit.Split('\n');

        lines.Should().Contain("ExecStart=\"/home/ana/mis \\\"apps\\\"/100%%/$$HOME/iaconector\"");
        lines.Should().Contain("WorkingDirectory=\"/home/ana/mis \\\"apps\\\"/100%%/$HOME\"");
        lines.Should().Contain("Environment=\"PATH=/usr/local/bin:/usr/bin\"");
        lines.Should().Contain("Restart=always").And.Contain("RestartSec=30").And.Contain("WantedBy=default.target").And.Contain("After=network-online.target");
        unit.Should().NotContain("\r").And.EndWith("\n");
    }

    private static XDocument Task() {
        return XDocument.Parse(AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(@"C:\Programs\IAConector\iaconector.exe", @"C:\Windows\System32", _sid, new DateTime(2026, 12, 13, 9, 30, 0))));
    }

    private static string Value(List<XElement> dict, string key) {
        return dict[dict.FindIndex(e => e.Name.LocalName == "key" && e.Value == key) + 1].Value;
    }
}