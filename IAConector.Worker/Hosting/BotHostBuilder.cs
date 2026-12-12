using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Hosting;

internal static class BotHostBuilder {

    private const string _aspNetCoreVariablePrefix = "ASPNETCORE_";

    public static HostApplicationBuilder Create(string[] args) {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings {
            Args = args,
            Configuration = AspNetCoreVariablesBelowDotnetOnes(),
            ContentRootPath = AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory)
        });
        UserConfigFile.AddTo(builder.Configuration, UserConfigFile.ResolvePath());
        return builder;
    }

    private static ConfigurationManager AspNetCoreVariablesBelowDotnetOnes() {
        var configuration = new ConfigurationManager();
        configuration.AddEnvironmentVariables(_aspNetCoreVariablePrefix);
        return configuration;
    }
}
