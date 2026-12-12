using System.Reflection;
using IAConector.Abstractions.Diagnostics;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Modules.Pairing;
using IAConector.Abstractions.Pairing;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Application.Services.Approvals;
using IAConector.Application.Services.Security;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IAConector.Application;

public static class RegisterServicesExtensions {

    public static IServiceCollection AddApplicationServiceLayer(this IServiceCollection services) {
        services.AddCustomDefaultRegisterDependency(Assembly.GetExecutingAssembly().GetName().Name!);
        services.AddScoped(sp => new HttpClient());
        services.AddMemoryCache();
        services.AddSingleton<IMcpOAuthFlowCache, McpOAuthFlowCache>();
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
        services.AddSingleton<UnboundTopicMemory>();
        services.AddSingleton<AccessButtons>();
        services.AddSingleton<IAccessRequestNotifier, AccessRequestNotifier>();
        services.AddSingleton<ClaudeSkillCatalog>();
        services.AddSingleton<ISessionAttachmentInbox, SessionAttachmentInbox>();
        services.AddSingleton<ISessionMediaSender, SessionMediaSender>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<BotHealth>();

        return services;
    }

    public static IServiceCollection AddLocalAdmin(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration, string dataDirectory) {
        services.Configure<LocalControlOptions>(configuration.GetSection(LocalControlOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<BotHealth>();
        services.AddSingleton(sp => new AdminPinFile(AdminPinFile.PathIn(dataDirectory), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<AdminSessions>();
        services.TryAddSingleton<IPairingConfigWriter>(_ => new PairingConfigWriter());
        services.AddSingleton<PairingCoordinator>();
        services.AddSingleton<ITelegramPairingInbox>(sp => sp.GetRequiredService<PairingCoordinator>());
        services.AddSingleton<ILocalControlHandler, LocalAdminRequestHandler>();
        return services;
    }

    public static IServiceCollection AddChatAssistant(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration) {
        services.Configure<Options.ChatAssistantOptions>(configuration.GetSection(Options.ChatAssistantOptions.SectionName));
        return services;
    }

    public static IServiceCollection AddChatAccess(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration) {
        services.Configure<Options.ChatAccessOptions>(configuration.GetSection(Options.ChatAccessOptions.SectionName));
        services.AddScoped<ICurrentChatUser, CurrentChatUser>();
        return services;
    }
}
