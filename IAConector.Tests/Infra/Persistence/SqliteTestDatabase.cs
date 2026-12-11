using IAConector.Infra.EntityFramework;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Tests.Infra.Persistence;

/// <summary>Base en memoria con las migraciones aplicadas. La conexión queda abierta: SQLite borra la base al cerrarla.</summary>
internal sealed class SqliteTestDatabase : IDisposable {
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<IAConectorDbContext> _options;

    public SqliteTestDatabase() {
        _connection.Open();
        var builder = new DbContextOptionsBuilder<IAConectorDbContext>();
        SqliteOptionsConfigurator.UseIAConectorSqlite(builder, _connection);
        _options = builder.Options;
        using var context = CreateContext();
        context.Database.Migrate();
    }

    public IAConectorDbContext CreateContext() => new(_options);

    public void Dispose() => _connection.Dispose();
}

/// <summary>Base en un archivo temporal, para lo que necesita varias conexiones de verdad (WAL, escritores que compiten).</summary>
internal sealed class SqliteTestFile : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
    private readonly DbContextOptions<IAConectorDbContext> _options;

    public SqliteTestFile() {
        DatabasePath = Path.Combine(_directory, "test.db");
        var builder = new DbContextOptionsBuilder<IAConectorDbContext>();
        SqliteOptionsConfigurator.UseIAConectorSqlite(builder, SqliteOptionsConfigurator.BuildConnectionString(DatabasePath));
        _options = builder.Options;
    }

    public string DatabasePath { get; }

    public IAConectorDbContext CreateContext() => new(_options);

    public void Dispose() {
        SqliteConnection.ClearAllPools();
        try {
            Directory.Delete(_directory, recursive: true);
        } catch(IOException) {
        }
    }
}
