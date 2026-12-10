using IAConector.Infra.Herdr.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.Herdr;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddHerdrClient(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<HerdrClientOptions>(configuration.GetSection(HerdrClientOptions.SectionName));
        services.AddSingleton<IHerdrProcessRunner, HerdrProcessRunner>();
        services.AddSingleton<IHerdrClient, HerdrCliClient>();
        return services;
    }
}
