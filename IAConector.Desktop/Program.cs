using Avalonia;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;
using Velopack;

namespace IAConector.Desktop;

public static class Program {

    [STAThread]
    public static int Main(string[] args) {
        var velopack = VelopackApp.Build().SetAutoApplyOnStartup(false);
        if(OperatingSystem.IsWindows()) {
            velopack = velopack.OnBeforeUninstallFastCallback(_ => UninstallCleanup.Run());
        }

        velopack.Run();
        var environment = DesktopServices.DefaultEnvironment();
        using var instance = DesktopInstance.TryClaim(DesktopServices.DesktopStateFolder(environment));
        if(instance == null) {
            return 0;
        }

        App.Environment = environment;
        App.Instance = instance;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
    }
}