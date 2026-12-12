using System.Reflection;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace IAConector.Infra.EntityFramework;

public static class SqliteOptionsConfigurator {
    public const string DefaultFileName = "iaconector.db";
    public const string MigrationsHistoryTableName = "efmigrationshistory";
    private const UnixFileMode _ownerOnlyDirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode _ownerOnlyFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static string DefaultDirectory() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, ServiceInfo.ServiceName);
    }

    public static string ResolvePath(string? configuredPath) {
        var directory = DefaultDirectory();
        if(string.IsNullOrWhiteSpace(configuredPath)) {
            return Path.Combine(directory, DefaultFileName);
        }

        var expanded = Environment.ExpandEnvironmentVariables(configuredPath.Trim());
        if(expanded.StartsWith("~/", StringComparison.Ordinal)) {
            expanded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), expanded.TrimStart('~', '/'));
        }
        return Path.GetFullPath(expanded, directory);
    }

    public static string BuildConnectionString(string databasePath) {
        var fullPath = Path.GetFullPath(databasePath);
        PrepareDatabaseFile(fullPath);
        return new SqliteConnectionStringBuilder {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = SqlitePragmaInterceptor.BusyTimeoutSeconds
        }.ToString();
    }

    private static void PrepareDatabaseFile(string fullPath) {
        var directory = Path.GetDirectoryName(fullPath)!;
        if(OperatingSystem.IsWindows()) {
            Directory.CreateDirectory(directory);
            return;
        }

        if(!Directory.Exists(directory)) {
            Directory.CreateDirectory(directory, _ownerOnlyDirectoryMode);
        }
        if(!File.Exists(fullPath)) {
            using var _ = new FileStream(fullPath, new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.Write, UnixCreateMode = _ownerOnlyFileMode });
        }
    }

    internal static DbContextOptionsBuilder UseIAConectorSqlite(DbContextOptionsBuilder optionsBuilder, string connectionString, bool sensitiveDataLogging = false) {
        return Configure(optionsBuilder.UseSqlite(connectionString, ConfigureSqlite), sensitiveDataLogging);
    }

    internal static DbContextOptionsBuilder UseIAConectorSqlite(DbContextOptionsBuilder optionsBuilder, SqliteConnection connection, bool sensitiveDataLogging = false) {
        return Configure(optionsBuilder.UseSqlite(connection, ConfigureSqlite), sensitiveDataLogging);
    }

    private static void ConfigureSqlite(SqliteDbContextOptionsBuilder options) {
        options.MigrationsHistoryTable(MigrationsHistoryTableName);
        options.MigrationsAssembly(Assembly.GetExecutingAssembly().FullName);
    }

    private static DbContextOptionsBuilder Configure(DbContextOptionsBuilder optionsBuilder, bool sensitiveDataLogging) {
        return optionsBuilder
            .AddInterceptors(SqlitePragmaInterceptor.Instance)
            .EnableDetailedErrors()
            .EnableSensitiveDataLogging(sensitiveDataLogging)
            .UseSnakeCaseNamingConvention();
    }
}
