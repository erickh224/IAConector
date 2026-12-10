using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Infra.EntityFramework.Seeds;

public static class SeedDb {

    public static Task SeedAsync(IServiceProvider valServices) {
        return Task.CompletedTask;
    }
}