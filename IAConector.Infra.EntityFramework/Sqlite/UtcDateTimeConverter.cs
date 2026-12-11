using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace IAConector.Infra.EntityFramework.Sqlite;

internal sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime> {
    public UtcDateTimeConverter()
        : base(value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc)) {
    }
}
