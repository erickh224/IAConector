using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework;

public static class DatabaseMigrationExtensions {
    public static async Task ApplyMigrationsAsync(this IAConectorDbContext context, CancellationToken cancellationToken = default) {
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;", cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
    }
}
