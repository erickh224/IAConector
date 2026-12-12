using System.Reflection;
using FluentValidation;
using IAConector.Application.Behaviors;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Application.Services.Approvals;
using IAConector.Application.Services.ResponseEnrichment;
using IAConector.Application.Services.Security;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IAConector.Application;

public static class RegisterServicesExtensions {

    public static IServiceCollection AddApplicationServiceLayer(this IServiceCollection services) {
        services.AddCustomDefaultRegisterDependency(Assembly.GetExecutingAssembly().GetName().Name!);
        services.AddAutoMapper(cfg => { }, Assembly.GetExecutingAssembly());
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        services.AddMediatR(Assembly.GetExecutingAssembly());
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(UnHandledExceptionBehaviour<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehaviour<,>));
        services.AddScoped(sp => new HttpClient());
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddHttpContextAccessor();
        services.AddSingleton<IResponseDateLocalizer, ResponseDateLocalizer>();
        services.AddMemoryCache();
        services.AddSingleton<IMcpOAuthFlowCache, McpOAuthFlowCache>();
        // Singleton a propósito: los pedidos de aprobación pendientes tienen que sobrevivir entre el
        // scope que los crea (el turno que llamó a la tool) y el que los resuelve (el callback_query).
        services.AddSingleton<IApprovalGate, ApprovalGate>();
        services.AddSingleton<IAgentTaskSessionTracker, AgentTaskSessionTracker>();
        services.AddSingleton<HerdrCreatedSessionRegistry>();
        services.AddSingleton<ClaudeSessionLauncher>();
        services.AddSingleton<HerdrControllerIdentity>();
        services.AddSingleton<IHerdrControllerKeeper, HerdrControllerKeeper>();
        services.AddSingleton<ClaudeTranscriptLocator>();
        services.AddSingleton<HerdrTranscriptMarks>();
        services.AddSingleton<HerdrReplyFilesQueue>();
        services.AddSingleton<IHerdrDelegationCoordinator, HerdrDelegationCoordinator>();
        services.AddScoped<IConversationScopeResolver, ConversationScopeResolver>();
        services.AddSingleton<IHerdrTopicSynchronizer, HerdrTopicSynchronizer>();
        services.AddSingleton<HerdrTopicIcons>();
        services.AddSingleton<IHerdrNotificationRouter, HerdrNotificationRouter>();
        services.AddSingleton<HerdrTurnMirror>();
        services.AddSingleton<HerdrTurnProgress>();
        services.AddSingleton<IHerdrTurnActions, HerdrTurnActions>();
        services.AddSingleton<IHerdrActivityMonitor, HerdrActivityMonitor>();
        services.AddSingleton<TopicScreenSettings>();
        services.AddSingleton<ChatCommandButtons>();
        services.AddSingleton<ClaudeSkillCatalog>();
        services.AddSingleton<ISessionAttachmentInbox, SessionAttachmentInbox>();
        services.AddSingleton<ISessionMediaSender, SessionMediaSender>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    public static IServiceCollection AddRegionalSettings(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration) {
        services.Configure<RegionalSettingsOptions>(configuration.GetSection(RegionalSettingsOptions.SectionName));
        return services;
    }

    public static IServiceCollection AddChatAssistant(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration) {
        services.Configure<Options.ChatAssistantOptions>(configuration.GetSection(Options.ChatAssistantOptions.SectionName));
        return services;
    }

    /// <summary>Control de acceso de los canales de chat (identidades, roles y conversaciones permitidas).</summary>
    public static IServiceCollection AddChatAccess(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration) {
        services.Configure<Options.ChatAccessOptions>(configuration.GetSection(Options.ChatAccessOptions.SectionName));
        services.AddScoped<ICurrentChatUser, CurrentChatUser>();
        return services;
    }
}
