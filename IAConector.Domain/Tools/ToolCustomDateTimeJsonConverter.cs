using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IAConector.Domain.Tools;

public class ToolCustomDateTimeJsonConverter : JsonConverter<DateTime?> {

    private readonly string _dateFormat = $"{ToolConst.DateFormatISO8601}";

    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        var dateString = reader.GetString();
        if(string.IsNullOrWhiteSpace(dateString)) {
            return null;
        }

        if(DateTimeOffset.TryParse(dateString, null, DateTimeStyles.RoundtripKind, out var dateTimeOffset)) {
            return dateTimeOffset.UtcDateTime;
        }

        return null;
    }

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options) {
        if(!value.HasValue) {
            writer.WriteNullValue();
            return;
        }

        var utc = value.Value.Kind == DateTimeKind.Utc
            ? value.Value
            : value.Value.ToUniversalTime();

        writer.WriteStringValue(utc.ToString(_dateFormat));
    }
}
