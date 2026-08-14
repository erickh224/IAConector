using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace IAConector.Application.Services.ResponseEnrichment;

public sealed class LocalDatesEnrichingConverterFactory : JsonConverterFactory {
    private readonly IHttpContextAccessor _httpContextAccessor;
    private static readonly Dictionary<Type, JsonConverter> _converterCache = new();

    public LocalDatesEnrichingConverterFactory(IHttpContextAccessor httpContextAccessor) {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public override bool CanConvert(Type typeToConvert) {
        return typeof(IEnrichWithLocalDates).IsAssignableFrom(typeToConvert) && typeToConvert.IsClass;
    }

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options) {
        if(!_converterCache.TryGetValue(typeToConvert, out var converter)) {
            var converterType = typeof(LocalDatesEnrichingConverter<>).MakeGenericType(typeToConvert);
            converter = (JsonConverter)Activator.CreateInstance(converterType, _httpContextAccessor)!;
            lock(_converterCache) {
                if(!_converterCache.ContainsKey(typeToConvert)) {
                    _converterCache[typeToConvert] = converter;
                }
            }
        }
        return converter;
    }
}

public sealed class LocalDatesEnrichingConverter<T> : JsonConverter<T> where T : class, IEnrichWithLocalDates {
    private readonly IHttpContextAccessor _httpContextAccessor;
    private static readonly IReadOnlyList<(PropertyInfo Property, string SerializedName)>? _localizableProps = GetLocalizableProperties();

    public LocalDatesEnrichingConverter(IHttpContextAccessor httpContextAccessor) {
        _httpContextAccessor = httpContextAccessor;
    }

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        return JsonSerializer.Deserialize<T>(ref reader, GetOptionsWithoutEnricher(options));
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) {
        if(value == null) {
            writer.WriteNullValue();
            return;
        }

        var baseOptions = GetOptionsWithoutEnricher(options);
        using var doc = JsonSerializer.SerializeToDocument(value, baseOptions);
        var root = doc.RootElement;

        var localizer = _httpContextAccessor.HttpContext?.RequestServices?.GetService(typeof(IResponseDateLocalizer)) as IResponseDateLocalizer;
        if(localizer == null || _localizableProps == null || _localizableProps.Count == 0) {
            root.WriteTo(writer);
            return;
        }

        writer.WriteStartObject();
        var nameWritten = new HashSet<string>(StringComparer.Ordinal);

        foreach(var prop in root.EnumerateObject()) {
            writer.WritePropertyName(prop.Name);
            prop.Value.WriteTo(writer);
            nameWritten.Add(prop.Name);
        }

        foreach(var (property, serializedName) in _localizableProps) {
            var propVal = property.GetValue(value);
            if(propVal == null && (property.PropertyType == typeof(DateTime?) || !property.PropertyType.IsValueType)) {
                continue;
            }

            var localStr = property.PropertyType == typeof(DateTime?)
                ? localizer.ToLocalIso8601Nullable((DateTime?)propVal)
                : propVal is DateTime dt ? localizer.ToLocalIso8601(dt) : null;

            if(localStr == null) {
                continue;
            }

            var localKey = serializedName + "_local";
            if(!nameWritten.Contains(localKey)) {
                writer.WritePropertyName(localKey);
                writer.WriteStringValue(localStr);
            }
        }

        if(!nameWritten.Contains("time_zone")) {
            writer.WritePropertyName("time_zone");
            writer.WriteStringValue(localizer.TimeZoneId);
        }

        writer.WriteEndObject();
    }

    private static JsonSerializerOptions GetOptionsWithoutEnricher(JsonSerializerOptions options) {
        var o = new JsonSerializerOptions {
            PropertyNamingPolicy = options.PropertyNamingPolicy,
            DictionaryKeyPolicy = options.DictionaryKeyPolicy,
            DefaultIgnoreCondition = options.DefaultIgnoreCondition,
            NumberHandling = options.NumberHandling,
            WriteIndented = options.WriteIndented,
        };

        foreach(var c in options.Converters) {
            if(c is LocalDatesEnrichingConverterFactory || c is LocalDatesEnrichingConverter<T>) {
                continue;
            }
            o.Converters.Add(c);
        }

        return o;
    }

    private static IReadOnlyList<(PropertyInfo Property, string SerializedName)>? GetLocalizableProperties() {
        var list = new List<(PropertyInfo, string)>();
        var type = typeof(T);
        var namingPolicy = new SnakeCaseLowerNamingPolicy();

        foreach(var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
            if(prop.GetIndexParameters().Length > 0) {
                continue;
            }
            if(prop.GetCustomAttribute<LocalizableDateAttribute>() == null) {
                continue;
            }
            if(prop.PropertyType != typeof(DateTime) && prop.PropertyType != typeof(DateTime?)) {
                continue;
            }

            list.Add((prop, namingPolicy.ConvertName(prop.Name)));
        }

        return list.Count == 0 ? null : list;
    }
}

internal sealed class SnakeCaseLowerNamingPolicy : JsonNamingPolicy {
    public override string ConvertName(string name) {
        if(string.IsNullOrEmpty(name)) {
            return name;
        }

        var chars = new List<char> { char.ToLowerInvariant(name[0]) };
        for(var i = 1; i < name.Length; i++) {
            var c = name[i];
            if(char.IsUpper(c)) {
                chars.Add('_');
                chars.Add(char.ToLowerInvariant(c));
            }
            else {
                chars.Add(c);
            }
        }

        return new string(chars.ToArray());
    }
}
