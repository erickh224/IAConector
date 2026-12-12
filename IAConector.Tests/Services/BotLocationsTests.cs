using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.EntityFramework;
using Microsoft.Extensions.Configuration;

namespace IAConector.Tests.Services;

public sealed class BotLocationsTests {

    [Fact]
    public void Read_resolves_the_same_database_lock_and_pin_paths_as_the_bot() {
        var data = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Database:Path"] = Path.Combine(data, "bot.db"),
            ["Bot:InstanceLockPath"] = Path.Combine(data, "bot.lock"),
            ["LocalControl:Endpoint"] = "prueba"
        }).Build();

        var locations = BotLocations.Read(configuration, "config.json");

        locations.DatabaseFile.Should().Be(SqliteOptionsConfigurator.ResolvePath(Path.Combine(data, "bot.db")));
        locations.DataDirectory.Should().Be(data);
        locations.InstanceLockFile.Should().Be(Path.Combine(data, "bot.lock"));
        locations.PinFile.Should().Be(Path.Combine(data, "admin-pin.json"));
        locations.LocalControl.Endpoint.Should().Be("prueba");
    }
}
