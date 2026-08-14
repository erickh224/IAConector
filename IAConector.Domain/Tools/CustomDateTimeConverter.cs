using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IAConector.Domain.Tools;

public class CustomDateTimeConverter : JsonConverter<DateTime> {

    private const string _dateFormat = $"{ToolConst.DateFormatISO8601}";

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        if(reader.TokenType != JsonTokenType.String) {
            throw new JsonException();
        }

        var dateString = reader.GetString();

        if(DateTime.TryParseExact(dateString, _dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)) {
            return DateTime.SpecifyKind(date.ToUniversalTime(), DateTimeKind.Utc);
        }

        if(DateTime.TryParseExact(dateString, "yyyy-MM-ddTHH:mm:ssK", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out date)) {
            return DateTime.SpecifyKind(date.ToUniversalTime(), DateTimeKind.Utc);
        }

        if(DateTime.TryParseExact(dateString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date)) {
            return DateTime.SpecifyKind(date, DateTimeKind.Utc);
        }

        if(DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date)) {
            return DateTime.SpecifyKind(date, DateTimeKind.Utc);
        }

        throw new JsonException($"Date format must be {_dateFormat} or yyyy-MM-dd or yyyy-MM-ddTHH:mm:ss");
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        writer.WriteStringValue(utc.ToString(_dateFormat));
    }
}
