using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IAConector.Infra.EntityFramework.Sqlite;

internal sealed class SqlitePragmaInterceptor : DbConnectionInterceptor {
    public const int BusyTimeoutSeconds = 30;

    public static readonly SqlitePragmaInterceptor Instance = new();

    private static readonly string Pragmas = $"PRAGMA busy_timeout = {BusyTimeoutSeconds * 1000}; PRAGMA synchronous = NORMAL;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) {
        using var command = connection.CreateCommand();
        command.CommandText = Pragmas;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default) {
        await using var command = connection.CreateCommand();
        command.CommandText = Pragmas;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
