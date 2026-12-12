using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Pairing;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Features.Shell;
using IAConector.Desktop.Features.Status;
using IAConector.Infra.Telegram.Setup;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Desktop.Services;

public static class DesktopServices {

    public static IServiceCollection AddDesktop(this IServiceCollection services, IBotEnvironment environment) {
        services.AddSingleton(environment);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IUiTicker, DispatcherTicker>();
        services.AddSingleton<IFileLauncher, FileLauncher>();
        services.AddSingleton<ILinkLauncher, LinkLauncher>();
        services.AddSingleton<IQrCodeRenderer, QrCodeRenderer>();
        services.AddSingleton<IBotChannel>(sp => new LocalControlBotChannel(sp.GetRequiredService<IBotEnvironment>()));
        services.AddSingleton<IBotServiceController, BotServiceController>();
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(TelegramChatSearch.PollTimeoutSeconds + 30) });
        services.AddSingleton(sp => new TelegramSetupClient(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IUserSetupService, UserSetupService>();
        services.AddSingleton<AdminSessionStore>();
        services.AddSingleton<StatusViewModel>();
        services.AddSingleton<SetupViewModel>();
        services.AddSingleton<PinViewModel>();
        services.AddSingleton<PeopleViewModel>();
        services.AddSingleton<PairingViewModel>();
        services.AddSingleton<ShellViewModel>();
        return services;
    }

    public static IBotEnvironment DefaultEnvironment() {
        return new BotEnvironment(AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory));
    }
}