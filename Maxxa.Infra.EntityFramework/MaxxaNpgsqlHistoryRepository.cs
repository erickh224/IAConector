using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations.Internal;

namespace Maxxa.Infra.EntityFramework;

/// <summary>
/// Detección explícita de <c>api.efmigrationshistory</c> para evitar 42P07 en Npgsql/EF Core 8
/// cuando SearchPath y schema de historial no coinciden.
/// </summary>
internal sealed class MaxxaNpgsqlHistoryRepository : NpgsqlHistoryRepository {
    public MaxxaNpgsqlHistoryRepository(HistoryRepositoryDependencies dependencies)
        : base(dependencies) {
    }

    protected override string ExistsSql
        => $"""
            SELECT EXISTS (
                SELECT 1
                FROM pg_catalog.pg_class AS c
                JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace
                WHERE n.nspname = '{TableSchema}' AND c.relname = '{TableName}'
            );
            """;
}
