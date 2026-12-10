using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework;

public static class DatabaseMigrationExtensions {
    public static async Task ApplyMigrationsAsync(this PosgreSqlDbContext context, CancellationToken cancellationToken = default) {
        await context.Database.ExecuteSqlRawAsync(
            $"""CREATE SCHEMA IF NOT EXISTS "{PostgreSqlOptionsConfigurator.DefaultSchema}";""",
            cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
    }
}
