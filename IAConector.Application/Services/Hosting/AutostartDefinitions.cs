using System.Globalization;
using System.Security;
using System.Text;

namespace IAConector.Application.Services.Hosting;

public sealed record WindowsTaskDefinition(string ExecutablePath, string SystemDirectory, string UserSid, DateTime RepetitionStart);

public sealed record UnixAgentDefinition(string ExecutablePath, string PathVariable);

public static class AutostartDefinitions {

    public const string SupervisedFlag = "--supervised";
    public const string RunCommand = "run";
    public const string RepetitionInterval = "PT15M";

    private const string _wakeQuery = "<QueryList><Query Id=\"0\" Path=\"System\">"
        + "<Select Path=\"System\">*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]</Select>"
        + "<Select Path=\"System\">*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=507]]</Select>"
        + "</Query></QueryList>";

    public static Encoding WindowsTaskEncoding { get; } = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);

    public static string WindowsTaskArguments(string executablePath) {
        return $"--headless \"{executablePath}\" {RunCommand} {SupervisedFlag}";
    }

    public static string WindowsTaskXml(WindowsTaskDefinition definition) {
        var conhost = Path.Combine(definition.SystemDirectory, "conhost.exe");
        var workingDirectory = Path.GetDirectoryName(definition.ExecutablePath) ?? definition.SystemDirectory;
        var user = Xml(definition.UserSid);
        var start = definition.RepetitionStart.ToString("s", CultureInfo.InvariantCulture);
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Mantiene IAConector corriendo sin ventana: lo arranca al iniciar sesión, al desbloquear y al despertar, y lo vuelve a levantar si se cae. Se quita con «iaconector autostart off».</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{user}</UserId>
                </LogonTrigger>
                <TimeTrigger>
                  <Enabled>true</Enabled>
                  <StartBoundary>{start}</StartBoundary>
                  <Repetition>
                    <Interval>{RepetitionInterval}</Interval>
                    <StopAtDurationEnd>false</StopAtDurationEnd>
                  </Repetition>
                </TimeTrigger>
                <SessionStateChangeTrigger>
                  <Enabled>true</Enabled>
                  <StateChange>SessionUnlock</StateChange>
                  <UserId>{user}</UserId>
                </SessionStateChangeTrigger>
                <EventTrigger>
                  <Enabled>true</Enabled>
                  <Subscription>{Xml(_wakeQuery)}</Subscription>
                </EventTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
                <RestartOnFailure>
                  <Interval>PT1M</Interval>
                  <Count>3</Count>
                </RestartOnFailure>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{Xml(conhost)}</Command>
                  <Arguments>{Xml(WindowsTaskArguments(definition.ExecutablePath))}</Arguments>
                  <WorkingDirectory>{Xml(workingDirectory)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """.ReplaceLineEndings("\r\n");
    }

    public static string LaunchdPlist(UnixAgentDefinition definition) {
        var workingDirectory = UnixDirectory(definition.ExecutablePath);
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key><string>{AutostartNames.LaunchdLabel}</string>
              <key>ProgramArguments</key><array><string>{Xml(definition.ExecutablePath)}</string></array>
              <key>WorkingDirectory</key><string>{Xml(workingDirectory)}</string>
              <key>EnvironmentVariables</key><dict><key>PATH</key><string>{Xml(definition.PathVariable)}</string></dict>
              <key>RunAtLoad</key><true/>
              <key>KeepAlive</key><true/>
              <key>ThrottleInterval</key><integer>30</integer>
            </dict>
            </plist>

            """.ReplaceLineEndings("\n");
    }

    public static string SystemdUnit(UnixAgentDefinition definition) {
        var workingDirectory = UnixDirectory(definition.ExecutablePath);
        return $"""
            [Unit]
            Description=IAConector (Telegram con tus sesiones de herdr)
            After=network-online.target

            [Service]
            ExecStart={SystemdQuote(definition.ExecutablePath, inCommandLine: true)}
            WorkingDirectory={SystemdQuote(workingDirectory, inCommandLine: false)}
            Environment={SystemdQuote("PATH=" + definition.PathVariable, inCommandLine: false)}
            Restart=always
            RestartSec=30
            StandardOutput=null
            StandardError=journal

            [Install]
            WantedBy=default.target

            """.ReplaceLineEndings("\n");
    }

    public static string SystemdQuote(string value, bool inCommandLine) {
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("%", "%%", StringComparison.Ordinal);
        if(inCommandLine) {
            escaped = escaped.Replace("$", "$$", StringComparison.Ordinal);
        }

        return $"\"{escaped}\"";
    }

    private static string UnixDirectory(string path) {
        var separator = path.LastIndexOf('/');
        return separator > 0 ? path[..separator] : "/";
    }

    private static string Xml(string value) {
        return SecurityElement.Escape(value);
    }
}