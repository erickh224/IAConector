using AwesomeAssertions;
using IAConector.Domain.Models;
using IAConector.Infra.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace IAConector.Tests.Infra.Persistence;

public class SqliteDatabaseTests {

    [Fact]
    public async Task Migrations_apply_on_an_empty_file_and_match_the_model() {
        using var database = new SqliteTestFile();
        await using var context = database.CreateContext();

        await context.ApplyMigrationsAsync();

        File.Exists(database.DatabasePath).Should().BeTrue();
        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        context.Database.HasPendingModelChanges().Should().BeFalse();
        var tables = await context.Database.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table'").ToListAsync();
        tables.Should().Contain(["chat_principals", "chat_identities", "session_topics", "agent_mode_states", "mcp_server_configs", "agent_jobs", "herdr_delegations", "herdr_transcript_marks"]);
        tables.Should().NotContain(["users", "data_log"]);
    }

    [Fact]
    public async Task Migrated_file_uses_write_ahead_logging() {
        using var database = new SqliteTestFile();
        await using var context = database.CreateContext();
        await context.ApplyMigrationsAsync();

        var journalMode = await context.Database.SqlQueryRaw<string>("SELECT journal_mode AS \"Value\" FROM pragma_journal_mode()").SingleAsync();

        journalMode.Should().Be("wal");
    }

    [Fact]
    public void Default_path_is_in_the_per_user_data_folder() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        SqliteOptionsConfigurator.ResolvePath(null).Should().Be(Path.Combine(localAppData, "IAConector", "iaconector.db"));
        SqliteOptionsConfigurator.ResolvePath("  ").Should().Be(Path.Combine(localAppData, "IAConector", "iaconector.db"));
    }

    [Fact]
    public void Relative_path_is_resolved_against_the_data_folder_and_absolute_path_is_kept() {
        var absolute = Path.Combine(Path.GetTempPath(), "otra", "bot.db");

        SqliteOptionsConfigurator.ResolvePath("respaldo.db").Should().Be(Path.Combine(SqliteOptionsConfigurator.DefaultDirectory(), "respaldo.db"));
        SqliteOptionsConfigurator.ResolvePath(absolute).Should().Be(absolute);
    }

    [Fact]
    public void Connection_string_creates_the_missing_folder() {
        using var database = new SqliteTestFile();

        SqliteOptionsConfigurator.BuildConnectionString(database.DatabasePath).Should().Contain(database.DatabasePath);

        Directory.Exists(Path.GetDirectoryName(database.DatabasePath)).Should().BeTrue();
    }

    // En Windows la carpeta del usuario ya es privada por ACL; en macOS y Linux el umask dejaría la base legible por otros.
    [Fact]
    public async Task On_unix_a_new_database_and_its_folder_are_private_to_the_owner() {
        if(OperatingSystem.IsWindows()) {
            return;
        }
        using var database = new SqliteTestFile();
        await using var context = database.CreateContext();
        await context.ApplyMigrationsAsync();

        File.GetUnixFileMode(database.DatabasePath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(Path.GetDirectoryName(database.DatabasePath)!).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task Dates_come_back_as_utc_and_still_filter_and_order_chronologically() {
        using var database = new SqliteTestDatabase();
        var noon = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        await using(var context = database.CreateContext()) {
            context.ChatInteractions.AddRange(
                Interaction("tarde", noon.AddHours(5)),
                Interaction("temprano", noon.AddMilliseconds(-1)),
                Interaction("mediodia", noon),
                Interaction("medio segundo", noon.AddMilliseconds(500)));
            await context.SaveChangesAsync();
        }

        await using var reader = database.CreateContext();
        var ordered = await reader.ChatInteractions.OrderBy(x => x.CreatedAt).ToListAsync();
        var beforeOneOClock = await reader.ChatInteractions.Where(x => x.CreatedAt < noon.AddHours(1)).CountAsync();

        ordered.Select(x => x.InboundText).Should().Equal("temprano", "mediodia", "medio segundo", "tarde");
        ordered.Should().OnlyContain(x => x.CreatedAt.Kind == DateTimeKind.Utc);
        ordered[1].CreatedAt.Should().Be(noon);
        beforeOneOClock.Should().Be(3);
    }

    private static ChatInteraction Interaction(string text, DateTime createdAt) => new() {
        Id = Guid.NewGuid(),
        Channel = "Telegram",
        ConversationId = "chat",
        SenderId = "1",
        InboundText = text,
        Status = "ok",
        CreatedAt = createdAt
    };

    [Fact]
    public void Sensitive_data_logging_is_off_unless_asked_for() {
        SensitiveDataLogging(enabled: false).Should().BeFalse();
        SensitiveDataLogging(enabled: true).Should().BeTrue();
    }

    private static bool SensitiveDataLogging(bool enabled) {
        var builder = new DbContextOptionsBuilder<IAConectorDbContext>();
        SqliteOptionsConfigurator.UseIAConectorSqlite(builder, "Data Source=:memory:", enabled);
        return builder.Options.FindExtension<CoreOptionsExtension>()!.IsSensitiveDataLoggingEnabled;
    }
}
