using IAConector.Abstractions.Diagnostics;
using IAConector.Application;
using IAConector.Application.Options;
using IAConector.Application.Services.Maintenance;
using IAConector.Infra.Documents;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.Herdr;
using IAConector.Infra.Telegram;
using IAConector.Infra.Whisper;
using IAConector.Worker.Http;
using IAConector.Worker.Services.Chat;
using IAConector.Worker.Services.Voice;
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
        services.AddHerdr(configuration);
        services.AddSerilog();
        services.AddOnDemandHttp(configuration);
        services.AddLocalControl(configuration);
        return builder;
    }

    private static void AddChatChannels(this IServiceCollection services, IConfiguration configuration) {
        services.AddChatAccess(configuration);
        services.AddApplicationServiceLayer();
        services.AddPdfRendering(configuration);
        services.AddTelegram(configuration);
        services.AddChatConnectors();
        services.AddWhisperTranscription(configuration);
        services.AddHostedService<VoiceModelDownloadService>();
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

    private static void AddHerdr(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<WorkspaceOptions>(configuration.GetSection(WorkspaceOptions.SectionName));
        services.Configure<HerdrSessionsOptions>(configuration.GetSection(HerdrSessionsOptions.SectionName));
        services.AddHerdrClient(configuration);
    }
}