using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

/// <summary>
/// La configuración que vería el bot, para los subcomandos que no lo levantan: appsettings.json de la carpeta del
/// programa, el config.json del usuario, appsettings.&lt;Entorno&gt;.json y las variables de entorno, en ese orden.
/// </summary>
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
