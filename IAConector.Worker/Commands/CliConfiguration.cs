using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

internal static class CliConfiguration {

    public static IConfiguration Load(string userConfigPath) {
        var contentRoot = AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environments.Production;
        var builder = new ConfigurationBuilder()
            .SetBasePath(contentRoot)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
        UserConfigFile.AddTo(builder, userConfigPath);
        return builder
            .AddJsonFile($"appsettings.{environment}.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();
    }
}
