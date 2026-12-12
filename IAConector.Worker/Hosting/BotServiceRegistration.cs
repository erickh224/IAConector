using IAConector.Abstractions.Diagnostics;
using IAConector.Application;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Application.Services.Maintenance;
using IAConector.Domain.Tools;
using IAConector.Infra.Anthropic;
using IAConector.Infra.ClaudeCode;
using IAConector.Infra.Documents;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.GoogleChat;
using IAConector.Infra.Herdr;
using IAConector.Infra.Mcp;
using IAConector.Infra.OpenAi;
using IAConector.Infra.Telegram;
using IAConector.Infra.WhatsApp;
using IAConector.Worker.Http;
using IAConector.Worker.Services.Chat;
using Microsoft.AspNetCore.DataProtection;
using Serilog;

namespace IAConector.Worker.Hosting;

internal static class BotServiceRegistration {

    public static HostApplicationBuilder AddBotServices(this HostApplicationBuilder builder, BotHealth health) {
        var services = builder.Services;
        var configuration = builder.Configuration;
        services.AddSingleton(health);
        services.AddChatChannels(configuration);
        services.AddChatBackgroundServices(configuration);
        services.AddBotPersistence(configuration);
        services.AddAgentTooling(configuration);
        services.AddOwnerOnlySecretProtection();
        services.AddSerilog();
        services.AddTracing(configuration);
        services.AddOnDemandHttp(configuration);
        services.AddLocalControl(configuration);
        return builder;
    }

    private static void AddChatChannels(this IServiceCollection services, IConfiguration configuration) {
        services.AddChatAssistant(configuration);
        services.AddChatAccess(configuration);
        services.AddApplicationServiceLayer();
        services.AddClaude(configuration);
        services.AddOpenAiSpeechToText(configuration);
        services.AddDocumentExtraction();
        services.AddLocalKnowledge(configuration);
        services.AddPdfRendering(configuration);
        services.AddWhatsApp(configuration);
        services.AddGoogleChat(configuration);
        services.AddTelegram(configuration);
        services.AddChatConnectors();
    }

    private static void AddChatBackgroundServices(this IServiceCollection services, IConfiguration configuration) {
        services.AddSingleton<ChatWebhookBackgroundProcessor>();
        services.AddSingleton<TelegramPollingHostedService>();
        services.AddSingleton<ITelegramUpdateSink>(sp => sp.GetRequiredService<TelegramPollingHostedService>());
        services.AddHostedService(sp => sp.GetRequiredService<TelegramPollingHostedService>());
        services.AddHostedService<TelegramCommandMenuService>();
        services.Configure<AgentJobProcessorOptions>(configuration.GetSection(AgentJobProcessorOptions.SectionName));
        services.AddHostedService<AgentJobProcessorService>();
        services.AddHostedService<HerdrDelegationWatcherService>();
        services.AddHostedService<HerdrActivityWatcherService>();
        services.AddHostedService<HerdrControllerWatcherService>();
    }

    private static void AddBotPersistence(this IServiceCollection services, IConfiguration configuration) {
        var databaseOptions = BotDatabase.ReadOptions(configuration);
        services.AddPersistenceSqlite(BotDatabase.ResolvePath(configuration), databaseOptions.EnableSensitiveDataLogging);
        services.Configure<RetentionOptions>(configuration.GetSection(RetentionOptions.SectionName));
        services.AddHostedService<DataRetentionService>();
    }

    private static void AddAgentTooling(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<McpOptions>(configuration.GetSection(McpOptions.SectionName));
        services.Configure<ToolPolicyOptions>(configuration.GetSection(ToolPolicyOptions.SectionName));
        services.Configure<WorkspaceOptions>(configuration.GetSection(WorkspaceOptions.SectionName));
        services.Configure<AgentModeOptions>(configuration.GetSection(AgentModeOptions.SectionName));
        services.AddMcpLocal(configuration);
        services.AddClaudeCodeAgentRunner(configuration);
        services.Configure<HerdrSessionsOptions>(configuration.GetSection(HerdrSessionsOptions.SectionName));
        services.AddHerdrClient(configuration);
    }

    private static void AddOwnerOnlySecretProtection(this IServiceCollection services) {
        if(DataProtectionKeyFolder.DefaultUnixPath(Environment.GetEnvironmentVariable) is { } keyFolder) {
            try {
                DataProtectionKeyFolder.RestrictToOwner(keyFolder);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                Log.Warning("No pude dejar solo para tu usuario la carpeta de llaves {KeyFolder:l}: {Error}", keyFolder, ex.Message);
            }
        }

        services.AddDataProtection();
    }

    private static void AddTracing(this IServiceCollection services, IConfiguration configuration) {
        configuration["ElasticApm:ServiceName"] = ServiceInfo.ElasticApmServiceName;
        services.AddAllElasticApm();
    }
}
