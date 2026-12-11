using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IAConector.Infra.EntityFramework;

public sealed class IAConectorDbContextFactory : IDesignTimeDbContextFactory<IAConectorDbContext> {
    public IAConectorDbContext CreateDbContext(string[] args) {
        var optionsBuilder = new DbContextOptionsBuilder<IAConectorDbContext>();
        SqliteOptionsConfigurator.UseIAConectorSqlite(optionsBuilder, "Data Source=:memory:");
        return new IAConectorDbContext(optionsBuilder.Options);
    }
}
