using IAConector.Application.Services.ResponseEnrichment;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Setup;

public sealed class ConfigureLocalDatesJsonOptions : IPostConfigureOptions<JsonOptions> {
    private readonly LocalDatesEnrichingConverterFactory _factory;

    public ConfigureLocalDatesJsonOptions(LocalDatesEnrichingConverterFactory factory) {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public void PostConfigure(string? name, JsonOptions options) {
        options.JsonSerializerOptions.Converters.Add(_factory);
    }
}
