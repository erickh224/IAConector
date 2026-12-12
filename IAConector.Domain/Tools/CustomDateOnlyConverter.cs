using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IAConector.Domain.Tools;

public class CustomDateOnlyConverter : JsonConverter<DateOnly> {
    private const string _dateFormat = "yyyy-MM-dd";

    public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        if(reader.TokenType != JsonTokenType.String)
            throw new JsonException();

        var dateString = reader.GetString();

        if(DateOnly.TryParseExact(dateString, _dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) {
            return date;
        }

        return DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime)
            ? DateOnly.FromDateTime(dateTime)
            : throw new JsonException($"Date format must be {_dateFormat} or a valid date string");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) {
        writer.WriteStringValue(value.ToString(_dateFormat));
    }
}

public class CustomNullableDateOnlyConverter : JsonConverter<DateOnly?> {
    private const string _dateFormat = "yyyy-MM-dd";

    public override DateOnly? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        if(reader.TokenType == JsonTokenType.Null) {
            return null;
        }

        if(reader.TokenType != JsonTokenType.String) {
            throw new JsonException();
        }

        var dateString = reader.GetString();

        if(string.IsNullOrWhiteSpace(dateString)) {
            return null;
        }

        if(DateOnly.TryParseExact(dateString, _dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) {
            return date;
        }

        return DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime)
            ? (DateOnly?)DateOnly.FromDateTime(dateTime)
            : throw new JsonException($"Date format must be {_dateFormat} or a valid date string");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly? value, JsonSerializerOptions options) {
        if(value.HasValue) {
            writer.WriteStringValue(value.Value.ToString(_dateFormat));
        }
        else {
            writer.WriteNullValue();
        }
    }
}