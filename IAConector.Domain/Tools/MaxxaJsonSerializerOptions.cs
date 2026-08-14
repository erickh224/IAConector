using System.Text.Json;
using System.Text.Json.Serialization;

namespace IAConector.Domain.Tools;

public static class MaxxaJsonSerializerOptions {

    private static readonly JsonSerializerOptions _loggingDefaults = CreateDefault();

    public static JsonSerializerOptions Logging => _loggingDefaults;

    public static JsonSerializerOptions CreateDefault() {
        var options = new JsonSerializerOptions();
        Configure(options);
        return options;
    }

    public static void Configure(JsonSerializerOptions options) {
        options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;

        AddConverterIfMissing<ToolCustomDateTimeJsonConverter>(options);
        AddConverterIfMissing<CustomDateTimeConverter>(options);
        AddConverterIfMissing<CustomDateOnlyConverter>(options);
        AddConverterIfMissing<CustomNullableDateOnlyConverter>(options);
    }

    private static void AddConverterIfMissing<TConverter>(JsonSerializerOptions options) where TConverter : JsonConverter, new() {
        if(options.Converters.Any(c => c is TConverter)) {
            return;
        }

        options.Converters.Add(new TConverter());
    }
}
