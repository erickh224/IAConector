using System.Security;
using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services.Updates;

public static class UninstallCleanupPlanner {

    public static IReadOnlyList<ServiceStep> Plan(AutostartRequest request, string? taskDefinition, string installRoot) {
        if(request.Host.Platform != UserConfigPlatform.Windows || request.CustomInstanceLock != null || taskDefinition == null) {
            return [];
        }

        return PointsInto(taskDefinition, installRoot) ? AutostartPlanner.Plan(AutostartAction.Off, request) : [];
    }

    public static bool PointsInto(string taskDefinition, string installRoot) {
        var botPath = InstallLayout.BotExecutable(installRoot);
        return taskDefinition.Contains(botPath, StringComparison.OrdinalIgnoreCase)
            || taskDefinition.Contains(SecurityElement.Escape(botPath), StringComparison.OrdinalIgnoreCase);
    }
}

internal static class UninstallCleanup {

    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(20);

    public static void Run() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        RunAsync().Wait(_budget);
    }

    private static async Task RunAsync() {
        var root = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!;
        var host = BotServiceControl.CurrentHost(InstallLayout.BotExecutable(root));
        var query = await SystemCommands.Instance.RunAsync(Path.Combine(host.SystemDirectory, "schtasks.exe"), ["/Query", "/TN", AutostartNames.WindowsTask, "/XML"]);
        var environment = DesktopServices.DefaultEnvironment();
        var request = BotServiceControl.AutostartRequestFor(host, environment.Current.Locations.InstanceLockFile);
        foreach(var step in UninstallCleanupPlanner.Plan(request, query.ExitCode == 0 ? query.Output : null, root)) {
            await BotServiceControl.ExecuteAsync(step);
        }
    }
}