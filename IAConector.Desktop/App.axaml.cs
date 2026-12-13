using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Desktop;

public sealed partial class App : Avalonia.Application {

    internal static IBotEnvironment? Environment { get; set; }

    internal static DesktopInstance? Instance { get; set; }

    public ServiceProvider? Services { get; private set; }

    public override void Initialize() {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted() {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            Services = new ServiceCollection().AddDesktop(Environment ?? DesktopServices.DefaultEnvironment()).BuildServiceProvider();
            Services.GetRequiredService<AppearanceService>().ApplyStored();
            var shell = Services.GetRequiredService<ShellViewModel>();
            var window = new MainWindow { DataContext = shell };
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => Services.Dispose();
            Instance?.OnWake(() => Dispatcher.UIThread.Post(() => Bring(window)));
            _ = ResumeAfterUpdateAsync(Services);
            _ = shell.StartAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task ResumeAfterUpdateAsync(IServiceProvider services) {
        var result = await services.GetRequiredService<IUpdateCoordinator>().ResumeAfterUpdateAsync();
        if(result != null) {
            services.GetRequiredService<IToastService>().Show(result.Succeeded ? "Actualización lista: el bot vuelve a arrancar como estaba." : result.Message);
        }
    }

    private static void Bring(Window window) {
        if(window.WindowState == WindowState.Minimized) {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        window.Activate();
    }
}