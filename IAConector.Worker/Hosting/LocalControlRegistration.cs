using IAConector.Abstractions.LocalControl;
using IAConector.Application;
using IAConector.Infra.LocalControl;
using IAConector.Worker.Services.Admin;
using Serilog;

namespace IAConector.Worker.Hosting;

internal static class LocalControlRegistration {

    public static void AddLocalControl(this IServiceCollection services, IConfiguration configuration) {
        services.AddLocalAdmin(configuration, LocalControlSettings.DataDirectoryOf(configuration));
        LocalControlSettings settings;
        try {
            settings = LocalControlSettings.Read(configuration);
        } catch(ArgumentException ex) {
            Log.Error("El canal local de administración queda apagado: {Error}", ex.Message);
            return;
        }

        if(!settings.Options.Enabled) {
            Log.Information("El canal local de administración está apagado (LocalControl:Enabled=false).");
            return;
        }

        services.AddSingleton(sp => new LocalControlServer(
            settings.Endpoint,
            sp.GetRequiredService<ILocalControlHandler>(),
            new LocalControlServerOptions { MaxConnections = settings.Options.MaxConnections },
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<LocalControlServer>()));
        services.AddHostedService<LocalControlHostedService>();
    }
}
