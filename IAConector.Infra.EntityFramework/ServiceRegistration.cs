using IAConector.Infra.EntityFramework.Repositories;
using IAConector.Infra.EntityFramework.UnitOfWorks;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.EntityFramework;

public static class ServiceRegistration {

    public static IServiceCollection AddPersistencePostgreSql(this IServiceCollection valServices, string connectionStringBdd) {
        valServices.AddDbContext<PosgreSqlDbContext>(p => PostgreSqlOptionsConfigurator.UseIAConectorPostgreSql(p, connectionStringBdd));

        valServices.AddScoped<IUnitOfWork, UnitOfWork>();
        valServices.AddTransient(typeof(IRepositoryAsync<>), typeof(RepositoryAsync<>));
        valServices.AddScoped<IAgentJobQueue, AgentJobQueue>();
        valServices.AddScoped<ISessionTopicMap, SessionTopicMap>();
        valServices.AddScoped<IHerdrDelegationStore, HerdrDelegationStore>();
        valServices.AddScoped<IHerdrTranscriptMarkStore, HerdrTranscriptMarkStore>();
        return valServices;
    }
}