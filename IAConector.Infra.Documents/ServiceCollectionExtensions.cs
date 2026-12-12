using IAConector.Infra.Documents.Options;
using IAConector.Infra.Documents.Pdf;
using IAConector.Abstractions.Documents;
using IAConector.Abstractions.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.Documents;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddDocumentExtraction(this IServiceCollection services) {
        services.AddSingleton<IDocumentTextExtractor, DocumentTextExtractor>();
        return services;
    }

    public static IServiceCollection AddPdfRendering(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<PdfOptions>(configuration.GetSection(PdfOptions.SectionName));
        services.AddSingleton<IMarkdownPdfRenderer, HeadlessBrowserPdfRenderer>();
        return services;
    }

    public static IServiceCollection AddLocalKnowledge(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<LocalKnowledgeOptions>(configuration.GetSection(LocalKnowledgeOptions.SectionName));
        services.AddSingleton<ILocalKnowledgeStore, LocalKnowledgeStore>();
        services.AddSingleton<IAgentPlaybookLoader, AgentPlaybookLoader>();
        return services;
    }
}
