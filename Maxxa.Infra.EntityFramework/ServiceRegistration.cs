using Maxxa.Infra.EntityFramework.Repositories;
using Maxxa.Infra.EntityFramework.UnitOfWorks;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Maxxa.Infra.EntityFramework;

public static class ServiceRegistration {

    public static IServiceCollection AddPersistencePostgreSql(this IServiceCollection valServices, string connectionStringBdd) {
        valServices.AddDbContext<PosgreSqlDbContext>(p => PostgreSqlOptionsConfigurator.UseMaxxaPostgreSql(p, connectionStringBdd));

        valServices.AddScoped<IUnitOfWork, UnitOfWork>();
        valServices.AddTransient(typeof(IRepositoryAsync<>), typeof(RepositoryAsync<>));
        valServices.AddScoped<IAgentJobQueue, AgentJobQueue>();
        valServices.AddScoped<ISessionTopicMap, SessionTopicMap>();
        return valServices;
    }
}