using IAConector.Infra.Documents.Options;
using IAConector.Infra.Documents.Pdf;
using IAConector.Abstractions.Documents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.Documents;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddPdfRendering(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<PdfOptions>(configuration.GetSection(PdfOptions.SectionName));
        services.AddSingleton<IMarkdownPdfRenderer, HeadlessBrowserPdfRenderer>();
        return services;
    }
}