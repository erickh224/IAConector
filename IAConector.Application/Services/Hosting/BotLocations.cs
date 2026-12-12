using IAConector.Abstractions.Hosting;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Options;
using Microsoft.Extensions.Configuration;

namespace IAConector.Application.Services.Hosting;

public sealed record BotLocations(
    string UserConfigFile,
    string LogFile,
    string DatabaseFile,
    string InstanceLockFile,
    LocalControlOptions LocalControl) {

    public string DataDirectory => Path.GetDirectoryName(DatabaseFile)!;

    public string PinFile => AdminPinFile.PathIn(DataDirectory);

    public static BotLocations Read(IConfiguration configuration, string userConfigPath) {
        var instance = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        var localControl = configuration.GetSection(LocalControlOptions.SectionName).Get<LocalControlOptions>() ?? new LocalControlOptions();
        return new BotLocations(
            userConfigPath,
            AppLogFile.DefaultPath(),
            BotDataPaths.ResolveDatabase(configuration[BotDataPaths.DatabasePathKey]),
            SingleInstanceLock.ResolvePath(instance.InstanceLockPath),
            localControl);
    }
}
