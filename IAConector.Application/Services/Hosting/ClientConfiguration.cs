using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace IAConector.Application.Services.Hosting;

public static class ClientConfiguration {

    public static IConfiguration Load(string userConfigPath) {
        return Load(userConfigPath, AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory));
    }

    public static IConfiguration Load(string userConfigPath, string contentRoot) {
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
