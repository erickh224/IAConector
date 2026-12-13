using System.Text.RegularExpressions;

namespace IAConector.Application.Services.Hosting;

public sealed record AutostartStatus(bool Installed, bool Paused, bool Outdated) {

    public static AutostartStatus NotInstalled { get; } = new(false, false, false);

    public bool Active => Installed && !Paused;
}

public static partial class AutostartStatusReader {

    private static readonly string[] _inactiveSystemdStates = ["inactive", "failed"];

    public static async Task<AutostartStatus> ReadAsync(ServiceHost host, ISystemCommands commands, CancellationToken cancellationToken = default) {
        switch(host.Platform) {
            case UserConfigPlatform.Windows:
                var query = await commands.RunAsync(Path.Combine(host.SystemDirectory, "schtasks.exe"), ["/Query", "/TN", AutostartNames.WindowsTask, "/XML"], cancellationToken);
                return FromWindowsTaskQuery(query);
            case UserConfigPlatform.MacOS:
                if(!File.Exists(host.AutostartDefinitionPath)) {
                    return AutostartStatus.NotInstalled;
                }

                var print = await commands.RunAsync("/bin/launchctl", ["print", $"gui/{host.UserId}/{AutostartNames.LaunchdLabel}"], cancellationToken);
                return new AutostartStatus(true, print.ExitCode != 0, false);
            default:
                if(!File.Exists(host.AutostartDefinitionPath)) {
                    return AutostartStatus.NotInstalled;
                }

                var show = await commands.RunAsync("systemctl", ["--user", "show", "--property=ActiveState", "--value", AutostartNames.SystemdUnit], cancellationToken);
                return FromSystemdActiveState(show);
        }
    }

    public static AutostartStatus FromWindowsTaskQuery(CommandResult query) {
        if(query.ExitCode != 0) {
            return AutostartStatus.NotInstalled;
        }

        var settings = SettingsBlock().Match(query.Output);
        var paused = settings.Success && DisabledFlag().IsMatch(settings.Value);
        var outdated = !query.Output.Contains(AutostartDefinitions.SupervisedFlag, StringComparison.Ordinal);
        return new AutostartStatus(true, paused, outdated);
    }

    public static AutostartStatus FromSystemdActiveState(CommandResult show) {
        var state = show.Output.Trim();
        var paused = show.ExitCode == 0 && _inactiveSystemdStates.Contains(state, StringComparer.OrdinalIgnoreCase);
        return new AutostartStatus(true, paused, false);
    }

    [GeneratedRegex(@"<Settings>.*?</Settings>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex SettingsBlock();

    [GeneratedRegex(@"<Enabled>\s*false\s*</Enabled>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DisabledFlag();
}