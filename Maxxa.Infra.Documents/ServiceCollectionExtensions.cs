using Maxxa.Infra.Documents.Options;
using Maxxa.Shared.Abstractions.Documents;
using Maxxa.Shared.Abstractions.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.Documents;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddDocumentExtraction(this IServiceCollection services) {
        services.AddSingleton<IDocumentTextExtractor, DocumentTextExtractor>();
        return services;
    }

    public static IServiceCollection AddLocalKnowledge(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<LocalKnowledgeOptions>(configuration.GetSection(LocalKnowledgeOptions.SectionName));
        services.AddSingleton<ILocalKnowledgeStore, LocalKnowledgeStore>();
        services.AddSingleton<IAgentPlaybookLoader, AgentPlaybookLoader>();
        return services;
    }
}
