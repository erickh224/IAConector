using IAConector.Infra.EntityFramework.Repositories;
using IAConector.Infra.EntityFramework.UnitOfWorks;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.EntityFramework;

public static class ServiceRegistration {

    public static IServiceCollection AddPersistenceSqlite(this IServiceCollection valServices, string databasePath, bool sensitiveDataLogging = false) {
        var connectionString = SqliteOptionsConfigurator.BuildConnectionString(databasePath);
        valServices.AddDbContext<IAConectorDbContext>(p => SqliteOptionsConfigurator.UseIAConectorSqlite(p, connectionString, sensitiveDataLogging));

        valServices.AddScoped<IUnitOfWork, UnitOfWork>();
        valServices.AddTransient(typeof(IRepositoryAsync<>), typeof(RepositoryAsync<>));
        valServices.AddScoped<IAgentJobQueue, AgentJobQueue>();
        valServices.AddScoped<ISessionTopicMap, SessionTopicMap>();
        valServices.AddScoped<IHerdrDelegationStore, HerdrDelegationStore>();
        valServices.AddScoped<IHerdrTranscriptMarkStore, HerdrTranscriptMarkStore>();
        valServices.AddScoped<IDataRetentionStore, DataRetentionStore>();
        return valServices;
    }
}
