using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IAConector.Infra.EntityFramework;

public sealed class PosgreSqlDbContextFactory : IDesignTimeDbContextFactory<PosgreSqlDbContext> {
    public PosgreSqlDbContext CreateDbContext(string[] args) {
        var connectionString = PostgreSqlOptionsConfigurator.NormalizeConnectionString(
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=localhost;Port=5432;Database=backend_template_example;User Id=sa;Password=Admin123.;");

        var optionsBuilder = new DbContextOptionsBuilder<PosgreSqlDbContext>();
        PostgreSqlOptionsConfigurator.UseIAConectorPostgreSql(optionsBuilder, connectionString);
        return new PosgreSqlDbContext(optionsBuilder.Options);
    }
}
