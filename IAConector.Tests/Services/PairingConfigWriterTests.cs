using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Modules.Pairing;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class PairingConfigWriterTests : IDisposable {

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_directory, "config.json");

    public void Dispose() {
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Owners_and_the_forum_group_go_to_the_same_keys_the_setup_writes() {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ConfigPath, """{"Telegram":{"Enabled":true,"BotToken":"1:abc","Mode":"Private"},"Herdr":{"AllowedRootPath":"C:/repos"}}""");
        var writer = new PairingConfigWriter(() => ConfigPath);

        writer.AddOwner(777, "Ana");
        writer.AddOwner(777, "Ana Pérez");
        writer.SetForumGroup(-1004001);

        var config = UserConfigFile.Load(ConfigPath);
        config["Telegram"]!["BotToken"]!.GetValue<string>().Should().Be("1:abc");
        config["Telegram"]!["Mode"]!.GetValue<string>().Should().Be("Forum");
        config["Telegram"]!["ForumChatId"]!.GetValue<string>().Should().Be("-1004001");
        config["Herdr"]!["AllowedRootPath"]!.GetValue<string>().Should().Be("C:/repos");
        var owner = config["ChatAccess"]!["Owners"]!.AsArray().Should().ContainSingle().Subject!.AsObject();
        owner["ExternalUserId"]!.GetValue<string>().Should().Be("777");
        owner["DisplayName"]!.GetValue<string>().Should().Be("Ana Pérez");
        UserConfigSetup.HasOwners(config).Should().BeTrue();
    }

    [Fact]
    public void Saving_only_the_bot_keeps_the_mode_and_the_owners() {
        var config = JsonNode.Parse("""{"Telegram":{"Mode":"Forum","ForumChatId":"-1001"},"ChatAccess":{"Owners":[{"Channel":"Telegram","ExternalUserId":"5"}]}}""")!.AsObject();

        UserConfigSetup.ApplyBot(config, "2:xyz", "OtroBot");

        config["Telegram"]!["Enabled"]!.GetValue<bool>().Should().BeTrue();
        config["Telegram"]!["BotUsername"]!.GetValue<string>().Should().Be("OtroBot");
        config["Telegram"]!["Mode"]!.GetValue<string>().Should().Be("Forum");
        UserConfigSetup.HasOwners(config).Should().BeTrue();
        UserConfigSetup.HasOwners(new JsonObject()).Should().BeFalse();
    }
}
