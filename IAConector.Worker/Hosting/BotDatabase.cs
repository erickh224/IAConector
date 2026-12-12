using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Mcp;
using IAConector.Abstractions.Mcp;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.Seeds;

namespace IAConector.Worker.Hosting;

internal static class BotDatabase {

    public static DatabaseOptions ReadOptions(IConfiguration configuration) {
        return configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
    }

    public static string ResolvePath(IConfiguration configuration) {
        return SqliteOptionsConfigurator.ResolvePath(ReadOptions(configuration).Path);
    }

    public static async Task InitializeAsync(this IHost host) {
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BotDatabase));
        var databasePath = ResolvePath(configuration);
        logger.LogInformation("Base de datos SQLite: {DatabasePath}", databasePath);
        if(!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"))) {
            logger.LogWarning("ConnectionStrings:DefaultConnection ya no se usa: IAConector guarda sus datos en SQLite ({DatabasePath}). Puedes borrar esa clave.", databasePath);
        }

        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        try {
            await services.GetRequiredService<IAConectorDbContext>().ApplyMigrationsAsync();
            await SeedDb.SeedAsync(services);
            await services.GetRequiredService<IChatAccessAppService>().BootstrapAsync();
            await services.GetRequiredService<IMcpServerManager>().BootstrapAsync();
            await services.GetRequiredService<IMcpLocalToolProvider>().WarmUpAsync();
        } catch(Exception ex) {
            Console.WriteLine($"An error occurred while migrating or initializing the database: {ex.Message}");
            throw;
        }
    }
}
