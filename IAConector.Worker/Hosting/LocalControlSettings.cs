using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Options;
using IAConector.Infra.LocalControl;

namespace IAConector.Worker.Hosting;

internal sealed record LocalControlSettings(LocalControlOptions Options, string DataDirectory, string PinPath, LocalControlEndpoint Endpoint) {

    public static string DataDirectoryOf(IConfiguration configuration) {
        return Path.GetDirectoryName(BotDatabase.ResolvePath(configuration))!;
    }

    public static LocalControlSettings Read(IConfiguration configuration) {
        var options = configuration.GetSection(LocalControlOptions.SectionName).Get<LocalControlOptions>() ?? new LocalControlOptions();
        var dataDirectory = DataDirectoryOf(configuration);
        return new LocalControlSettings(options, dataDirectory, AdminPinFile.PathIn(dataDirectory), LocalControlEndpoint.Resolve(dataDirectory, options.Endpoint));
    }
}
