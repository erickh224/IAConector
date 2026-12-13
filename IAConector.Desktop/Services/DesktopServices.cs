using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Features.Settings;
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
        services.AddSingleton<IAppearancePreferenceStore>(sp => new AppearancePreferenceStore(DesktopStateFolder(sp.GetRequiredService<IBotEnvironment>())));
        services.AddSingleton<AppearanceService>();
        services.AddSingleton<IAppearanceService>(sp => sp.GetRequiredService<AppearanceService>());
        services.AddSingleton<DialogService>();
        services.AddSingleton<IDialogService>(sp => sp.GetRequiredService<DialogService>());
        services.AddSingleton<ToastService>();
        services.AddSingleton<IToastService>(sp => sp.GetRequiredService<ToastService>());
        services.AddSingleton<IBotChannel>(sp => new LocalControlBotChannel(sp.GetRequiredService<IBotEnvironment>()));
        services.AddSingleton<IBotServiceController, BotServiceController>();
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(TelegramChatSearch.PollTimeoutSeconds + 30) });
        services.AddSingleton(sp => new TelegramSetupClient(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IUserSetupService, UserSetupService>();
        services.AddSingleton<ISetupProgressStore, SetupProgressStore>();
        services.AddSingleton<IBotSettingsReader>(_ => new BotSettingsReader(ContentRoot()));
        services.AddSingleton<AdminSessionStore>();
        services.AddSingleton<StatusServices>();
        services.AddSingleton<StatusViewModel>();
        services.AddSingleton<SetupViewModel>();
        services.AddSingleton<PinViewModel>();
        services.AddSingleton<PeopleServices>();
        services.AddSingleton<PeopleViewModel>();
        services.AddSingleton<SettingsServices>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<OnboardingViewModel>();
        services.AddSingleton<IOnboardingFlow>(sp => sp.GetRequiredService<OnboardingViewModel>());
        services.AddSingleton<ManualSetupHostViewModel>();
        services.AddSingleton<ShellServices>();
        services.AddSingleton<ShellViewModel>();
        return services;
    }

    public static string DesktopStateFolder(IBotEnvironment environment) {
        return Path.GetDirectoryName(environment.Current.Locations.InstanceLockFile)!;
    }

    public static IBotEnvironment DefaultEnvironment() {
        return new BotEnvironment(ContentRoot());
    }

    private static string ContentRoot() {
        return AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);
    }
}