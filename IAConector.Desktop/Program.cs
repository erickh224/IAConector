using Avalonia;
using IAConector.Desktop.Services;

namespace IAConector.Desktop;

public static class Program {

    [STAThread]
    public static int Main(string[] args) {
        var environment = DesktopServices.DefaultEnvironment();
        using var instance = DesktopInstance.TryClaim(Path.GetDirectoryName(environment.Current.Locations.InstanceLockFile)!);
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