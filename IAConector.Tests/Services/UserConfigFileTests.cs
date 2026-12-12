using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using Microsoft.Extensions.Configuration;

namespace IAConector.Tests.Services;

public sealed class UserConfigFileTests : IDisposable {

    private static readonly string _home = Path.Combine(Path.GetTempPath(), "home-ana");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-userconfig-tests", Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_dir, "nested", UserConfigFile.FileName);

    public void Dispose() {
        try {
            Directory.Delete(_dir, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public void Windows_uses_the_roaming_app_data_folder() {
        var appData = Path.Combine(_home, "AppData", "Roaming");

        UserConfigFile.ResolvePath(NoVariables, UserConfigPlatform.Windows, _home, appData)
            .Should().Be(Path.Combine(appData, "IAConector", "config.json"));
    }

    [Fact]
    public void MacOS_uses_application_support() {
        UserConfigFile.ResolvePath(NoVariables, UserConfigPlatform.MacOS, _home, string.Empty)
            .Should().Be(Path.Combine(_home, "Library", "Application Support", "IAConector", "config.json"));
    }

    [Fact]
    public void Linux_uses_dot_config_unless_xdg_config_home_is_set() {
        var xdg = Path.Combine(Path.GetTempPath(), "xdg");

        UserConfigFile.ResolvePath(NoVariables, UserConfigPlatform.Linux, _home, string.Empty)
            .Should().Be(Path.Combine(_home, ".config", "IAConector", "config.json"));
        UserConfigFile.ResolvePath(name => name == "XDG_CONFIG_HOME" ? xdg : null, UserConfigPlatform.Linux, _home, string.Empty)
            .Should().Be(Path.Combine(xdg, "IAConector", "config.json"));
        UserConfigFile.ResolvePath(name => name == "XDG_CONFIG_HOME" ? "relativa" : null, UserConfigPlatform.Linux, _home, string.Empty)
            .Should().Be(Path.Combine(_home, ".config", "IAConector", "config.json"));
    }

    [Fact]
    public void Environment_variable_points_to_another_file_on_every_platform() {
        var custom = Path.Combine(_dir, "otro.json");

        foreach(var platform in Enum.GetValues<UserConfigPlatform>()) {
            UserConfigFile.ResolvePath(name => name == UserConfigFile.PathVariable ? custom : null, platform, _home, _home).Should().Be(custom);
        }
    }

    [Fact]
    public void Missing_file_loads_as_an_empty_object() {
        UserConfigFile.Load(ConfigPath).Count.Should().Be(0);
    }

    [Fact]
    public void Save_creates_the_folder_and_loads_back_the_same_content() {
        var content = new JsonObject { ["Telegram"] = new JsonObject { ["BotToken"] = "123:abc", ["Mode"] = "Forum" } };

        UserConfigFile.Save(ConfigPath, content);

        var loaded = UserConfigFile.Load(ConfigPath);
        loaded["Telegram"]!["Mode"]!.GetValue<string>().Should().Be("Forum");
        File.Exists(ConfigPath + ".tmp").Should().BeFalse();
    }

    [Fact]
    public void Save_keeps_accents_and_emojis_readable() {
        UserConfigFile.Save(ConfigPath, new JsonObject { ["Nombre"] = "Ana Pérez ⚡" });

        File.ReadAllText(ConfigPath).Should().Contain("Ana Pérez ⚡");
    }

    [Fact]
    public void Saved_file_is_readable_only_by_its_owner_outside_windows() {
        if(OperatingSystem.IsWindows()) {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, "{}");
        File.SetUnixFileMode(ConfigPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        UserConfigFile.Save(ConfigPath, new JsonObject { ["Telegram"] = new JsonObject { ["BotToken"] = "123:abc" } });

        File.GetUnixFileMode(ConfigPath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public void Invalid_json_is_reported_instead_of_being_overwritten() {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, "{ esto no es json");

        var load = () => UserConfigFile.Load(ConfigPath);

        load.Should().Throw<InvalidDataException>().WithMessage($"*{ConfigPath}*");
    }

    [Fact]
    public void Comments_and_trailing_commas_written_by_hand_are_accepted() {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, "{\n  // a mano\n  \"Herdr\": { \"Enabled\": true, },\n}");

        UserConfigFile.Load(ConfigPath)["Herdr"]!["Enabled"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void User_file_overrides_appsettings_but_not_the_environment_file() {
        var appFolder = Directory.CreateDirectory(Path.Combine(_dir, "app")).FullName;
        File.WriteAllText(Path.Combine(appFolder, "appsettings.json"), """{"Herdr":{"AllowedRootPath":"base","ExecutablePath":"herdr"},"Telegram":{"Mode":"Private"}}""");
        File.WriteAllText(Path.Combine(appFolder, "appsettings.Development.json"), """{"Herdr":{"AllowedRootPath":"desarrollo"}}""");
        UserConfigFile.Save(ConfigPath, new JsonObject {
            ["Herdr"] = new JsonObject { ["AllowedRootPath"] = "usuario", ["ExecutablePath"] = "/opt/herdr" },
            ["Telegram"] = new JsonObject { ["Mode"] = "Forum" }
        });
        var builder = new ConfigurationBuilder()
            .SetBasePath(appFolder)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: false)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:Mode"] = "DesdeVariables" });

        UserConfigFile.AddTo(builder, ConfigPath);
        var configuration = builder.Build();

        configuration["Herdr:ExecutablePath"].Should().Be("/opt/herdr");
        configuration["Herdr:AllowedRootPath"].Should().Be("desarrollo");
        configuration["Telegram:Mode"].Should().Be("DesdeVariables");
    }

    [Fact]
    public void Missing_user_file_does_not_break_the_configuration() {
        var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["A"] = "1" });

        UserConfigFile.AddTo(builder, Path.Combine(_dir, "no-existe", "config.json"));

        builder.Build()["A"].Should().Be("1");
    }

    private static string? NoVariables(string name) {
        return null;
    }
}
