using IAConector.Application.Services.ResponseEnrichment;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Setup;

public sealed class ConfigureLocalDatesHttpJsonOptions : IPostConfigureOptions<JsonOptions> {
    private readonly LocalDatesEnrichingConverterFactory _factory;

    public ConfigureLocalDatesHttpJsonOptions(LocalDatesEnrichingConverterFactory factory) {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public void PostConfigure(string? name, JsonOptions options) {
        options.SerializerOptions.Converters.Add(_factory);
    }
}
