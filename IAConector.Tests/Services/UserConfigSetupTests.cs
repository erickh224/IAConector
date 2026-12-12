using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class UserConfigSetupTests {

    private static readonly UserConfigSetupAnswers _answers = new(
        "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0",
        "MiConectorBot",
        111222333,
        "Ana",
        -1001234567890,
        "/home/ana/repos",
        ["api", "web"],
        "/usr/local/bin/herdr",
        "/home/ana/.local/bin/claude",
        null);

    [Fact]
    public void Forum_answers_enable_telegram_in_forum_mode_with_the_owner() {
        var config = UserConfigSetup.Apply(new JsonObject(), _answers);

        config["Telegram"]!["Enabled"]!.GetValue<bool>().Should().BeTrue();
        config["Telegram"]!["BotToken"]!.GetValue<string>().Should().Be(_answers.BotToken);
        config["Telegram"]!["BotUsername"]!.GetValue<string>().Should().Be("MiConectorBot");
        config["Telegram"]!["Mode"]!.GetValue<string>().Should().Be("Forum");
        config["Telegram"]!["ForumChatId"]!.GetValue<string>().Should().Be("-1001234567890");
        var owner = config["ChatAccess"]!["Owners"]!.AsArray().Should().ContainSingle().Subject!.AsObject();
        owner["Channel"]!.GetValue<string>().Should().Be("Telegram");
        owner["ExternalUserId"]!.GetValue<string>().Should().Be("111222333");
        owner["DisplayName"]!.GetValue<string>().Should().Be("Ana");
    }

    [Fact]
    public void The_assistant_name_turns_on_the_controller_with_that_name() {
        var config = UserConfigSetup.Apply(new JsonObject(), _answers with { AssistantName = " Hermes " });

        config["Herdr"]!["Controller"]!["Enabled"]!.GetValue<bool>().Should().BeTrue();
        config["Herdr"]!["Controller"]!["Name"]!.GetValue<string>().Should().Be("Hermes");
        UserConfigSetup.SavedAssistantName(config).Should().Be("Hermes");
    }

    [Fact]
    public void Without_an_assistant_name_the_controller_is_off_and_keeps_its_other_keys() {
        var config = JsonNode.Parse("""{"Herdr":{"Controller":{"Enabled":true,"Name":"Hermes","Folder":"repos"}}}""")!.AsObject();

        UserConfigSetup.Apply(config, _answers with { AssistantName = null });

        config["Herdr"]!["Controller"]!["Enabled"]!.GetValue<bool>().Should().BeFalse();
        config["Herdr"]!["Controller"]!["Folder"]!.GetValue<string>().Should().Be("repos");
        UserConfigSetup.SavedAssistantName(config).Should().BeNull();
    }

    [Fact]
    public void Herdr_gets_the_folder_the_writable_names_and_the_executables() {
        var config = UserConfigSetup.Apply(new JsonObject(), _answers);

        config["Herdr"]!["Enabled"]!.GetValue<bool>().Should().BeTrue();
        config["Herdr"]!["AllowedRootPath"]!.GetValue<string>().Should().Be("/home/ana/repos");
        config["Herdr"]!["WritableMode"]!.GetValue<string>().Should().Be("Names");
        config["Herdr"]!["WritableSessionNames"]!.AsArray().Select(n => n!.GetValue<string>()).Should().Equal("api", "web");
        config["Herdr"]!["ExecutablePath"]!.GetValue<string>().Should().Be("/usr/local/bin/herdr");
        config["ClaudeCode"]!["ExecutablePath"]!.GetValue<string>().Should().Be("/home/ana/.local/bin/claude");
        config.ContainsKey("Anthropic").Should().BeFalse();
    }

    [Fact]
    public void All_sessions_writable_and_private_mode() {
        var config = UserConfigSetup.Apply(new JsonObject(), _answers with { ForumChatId = null, WritableSessionNames = null });

        config["Telegram"]!["Mode"]!.GetValue<string>().Should().Be("Private");
        config["Telegram"]!["ForumChatId"]!.GetValue<string>().Should().BeEmpty();
        config["Herdr"]!["WritableMode"]!.GetValue<string>().Should().Be("All");
        config["Herdr"]!["WritableSessionNames"]!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public void Missing_executables_keep_whatever_was_configured() {
        var config = JsonNode.Parse("""{"Herdr":{"ExecutablePath":"D:/herdr/herdr.exe"}}""")!.AsObject();

        UserConfigSetup.Apply(config, _answers with { HerdrExecutablePath = null, ClaudeExecutablePath = null });

        config["Herdr"]!["ExecutablePath"]!.GetValue<string>().Should().Be("D:/herdr/herdr.exe");
        config.ContainsKey("ClaudeCode").Should().BeFalse();
    }

    [Fact]
    public void Running_setup_again_keeps_unrelated_keys_and_other_owners() {
        var config = JsonNode.Parse("""
            {
              "Telegram": { "BotToken": "viejo", "TopicStatusIcons": { "Enabled": false } },
              "ChatAccess": { "Owners": [
                { "Channel": "Telegram", "ExternalUserId": "999", "DisplayName": "Luis" },
                { "Channel": "Telegram", "ExternalUserId": 111222333, "DisplayName": "Ana vieja" }
              ] },
              "Mcp": { "Local": [ { "Name": "filesystem" } ] },
              "Anthropic": { "ApiKey": "guardada" }
            }
            """)!.AsObject();

        UserConfigSetup.Apply(config, _answers);

        config["Telegram"]!["BotToken"]!.GetValue<string>().Should().Be(_answers.BotToken);
        config["Telegram"]!["TopicStatusIcons"]!["Enabled"]!.GetValue<bool>().Should().BeFalse();
        var owners = config["ChatAccess"]!["Owners"]!.AsArray();
        owners.Should().HaveCount(2);
        owners[1]!["DisplayName"]!.GetValue<string>().Should().Be("Ana");
        config["Mcp"]!["Local"]!.AsArray().Should().ContainSingle();
        config["Anthropic"]!["ApiKey"]!.GetValue<string>().Should().Be("guardada");
    }

    [Fact]
    public void New_anthropic_key_replaces_the_saved_one() {
        var config = JsonNode.Parse("""{"Anthropic":{"ApiKey":"guardada","Model":"x"}}""")!.AsObject();

        UserConfigSetup.Apply(config, _answers with { AnthropicApiKey = "nueva" });

        config["Anthropic"]!["ApiKey"]!.GetValue<string>().Should().Be("nueva");
        config["Anthropic"]!["Model"]!.GetValue<string>().Should().Be("x");
    }

    [Fact]
    public void Keeping_the_writable_sessions_leaves_the_saved_ones() {
        var config = JsonNode.Parse("""{"Herdr":{"WritableMode":"Names","WritableSessionNames":["api","controlador"]}}""")!.AsObject();

        UserConfigSetup.Apply(config, _answers with { WritableSessionNames = [], KeepWritableSessions = true });

        config["Herdr"]!["WritableMode"]!.GetValue<string>().Should().Be("Names");
        config["Herdr"]!["WritableSessionNames"]!.AsArray().Select(n => n!.GetValue<string>()).Should().Equal("api", "controlador");
    }

    [Fact]
    public void Keeping_without_saved_writable_sessions_writes_the_answer() {
        var config = UserConfigSetup.Apply(new JsonObject(), _answers with { KeepWritableSessions = true });

        config["Herdr"]!["WritableMode"]!.GetValue<string>().Should().Be("Names");
        config["Herdr"]!["WritableSessionNames"]!.AsArray().Select(n => n!.GetValue<string>()).Should().Equal("api", "web");
    }

    [Fact]
    public void Saved_writable_sessions_are_read_back_for_the_next_run() {
        UserConfigSetup.SavedWritableSessions(new JsonObject()).Should().BeNull();
        UserConfigSetup.SavedWritableSessions(JsonNode.Parse("""{"Herdr":{"WritableMode":"All"}}""")!.AsObject())!.All.Should().BeTrue();
        var names = UserConfigSetup.SavedWritableSessions(JsonNode.Parse("""{"Herdr":{"WritableMode":"Names","WritableSessionNames":["api"," "]}}""")!.AsObject())!;
        names.All.Should().BeFalse();
        names.Names.Should().Equal("api");
    }

    [Fact]
    public void Saved_values_are_offered_when_setup_runs_again() {
        var config = JsonNode.Parse("""{"Telegram":{"BotToken":"123:abc"},"Herdr":{"AllowedRootPath":"  "}}""")!.AsObject();

        UserConfigSetup.SavedValue(config, "Telegram", "BotToken").Should().Be("123:abc");
        UserConfigSetup.SavedValue(config, "Herdr", "AllowedRootPath").Should().BeNull();
        UserConfigSetup.SavedValue(config, "Anthropic", "ApiKey").Should().BeNull();
    }
}
