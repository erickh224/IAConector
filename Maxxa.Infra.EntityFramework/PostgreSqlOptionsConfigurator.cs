using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Maxxa.Infra.EntityFramework;

public static class PostgreSqlOptionsConfigurator {
    public const string DefaultSchema = "api";
    public const string MigrationsHistoryTableName = "efmigrationshistory";

    /// <summary>
    /// Aplica <c>Search Path=api</c> si la cadena no lo define. El esquema no va en appsettings.
    /// </summary>
    public static string NormalizeConnectionString(string connectionString) {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if(string.IsNullOrWhiteSpace(builder.SearchPath)) {
            builder.SearchPath = DefaultSchema;
        }
        return builder.ConnectionString;
    }

    internal static DbContextOptionsBuilder UseMaxxaPostgreSql(DbContextOptionsBuilder optionsBuilder, string connectionString) {
        var normalized = NormalizeConnectionString(connectionString);
        return optionsBuilder.UseNpgsql(normalized, npgsqlOptionsAction: o => {
            o.EnableRetryOnFailure();
            o.MigrationsHistoryTable(MigrationsHistoryTableName, DefaultSchema);
            o.MigrationsAssembly(Assembly.GetExecutingAssembly().FullName);
            // NO activar Npgsql.EnableLegacyTimestampBehavior: hace que "timestamp with time zone"
            // se materialice como DateTime Kind=Local (convertido a la zona del SO) en vez de Kind=Utc.
            // DateTime.UtcNow - valorDeLaBase resta ticks sin mirar el Kind, así que cualquier
            // comparación quedaba corrida por el offset de la zona horaria de la máquina —
            // en America/Santiago (UTC-4), 4 horas de más en cada cálculo de "cuánto pasó".
        })
        .ReplaceService<IHistoryRepository, MaxxaNpgsqlHistoryRepository>()
        .EnableDetailedErrors()
        .EnableSensitiveDataLogging()
        .UseSnakeCaseNamingConvention();
    }
}
