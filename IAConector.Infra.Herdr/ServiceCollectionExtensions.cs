using IAConector.Infra.Herdr.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Herdr;

public static class ServiceCollectionExtensions {

    public static IServiceCollection AddHerdrClient(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<HerdrClientOptions>(configuration.GetSection(HerdrClientOptions.SectionName));
        services.AddSingleton<IHerdrProcessRunner, HerdrProcessRunner>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<HerdrCliClient>();
        services.AddSingleton<IHerdrClient>(sp => new CachingHerdrClient(
            sp.GetRequiredService<HerdrCliClient>(),
            sp.GetRequiredService<IOptionsMonitor<HerdrClientOptions>>(),
            sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}
