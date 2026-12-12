using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class SetupProgressStoreTests : IDisposable {

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_directory, "config.json");

    public void Dispose() {
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_missing_file_means_nothing_is_configured_yet() {
        var progress = Store().Read();

        progress.Should().BeEquivalentTo(SetupProgress.Empty);
        progress.IsComplete.Should().BeFalse();
    }

    [Fact]
    public void Progress_is_read_from_what_the_configuration_already_has() {
        Write("""
            {"Telegram":{"BotToken":"123:abc","BotUsername":"MiConectorBot","Mode":"Forum","ForumChatId":"-1001"},
             "ChatAccess":{"Owners":[{"Channel":"Telegram","ExternalUserId":"5005","DisplayName":"Ana"},{"Channel":"Telegram","ExternalUserId":"5006"}]},
             "Herdr":{"AllowedRootPath":"C:/repos"}}
            """);

        var progress = Store().Read();

        progress.HasBotToken.Should().BeTrue();
        progress.BotUsername.Should().Be("MiConectorBot");
        progress.Owners.Should().Equal("Ana", "5006");
        progress.HasGroup.Should().BeTrue();
        progress.HasWorkspace.Should().BeTrue();
        progress.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void A_broken_file_is_reported_instead_of_thrown() {
        Write("{ esto no es json");

        Store().Read().LoadProblem.Should().StartWith("No pude leer la configuración actual");
    }

    [Fact]
    public void Choosing_the_private_chat_settles_the_group_without_a_forum() {
        Write("""{"Telegram":{"BotToken":"123:abc","Mode":"Forum","ForumChatId":"-1001"},"Custom":{"Keep":true}}""");

        Store().UsePrivateChatOnly().Saved.Should().BeTrue();

        var progress = Store().Read();
        progress.HasGroup.Should().BeFalse();
        progress.PrivateChatOnly.Should().BeTrue();
        progress.GroupSettled.Should().BeTrue();
        Load()["Custom"]!["Keep"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void Saving_the_workspace_writes_folder_assistant_writable_sessions_and_key_and_keeps_the_rest() {
        Write("""{"Telegram":{"BotToken":"123:abc"},"Custom":{"Keep":true}}""");

        var result = Store().SaveWorkspace(new WorkspaceForm(_directory, " Hermes ", "api, web", " sk-ant-1 "));

        result.Should().Be(new SetupSaveResult(true, null));
        var config = Load();
        config["Herdr"]!["AllowedRootPath"]!.GetValue<string>().Should().Be(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_directory)));
        config["Herdr"]!["ExecutablePath"]!.GetValue<string>().Should().Be("C:/bin/herdr.exe");
        config["Anthropic"]!["ApiKey"]!.GetValue<string>().Should().Be("sk-ant-1");
        config["Custom"]!["Keep"]!.GetValue<bool>().Should().BeTrue();
        var progress = Store().Read();
        progress.AssistantName.Should().Be("Hermes");
        progress.WritableSessions!.Names.Should().Equal("api", "web");
        progress.HasAnthropicKey.Should().BeTrue();
    }

    [Fact]
    public void Saving_without_an_assistant_or_key_leaves_them_out() {
        Write("""{"Anthropic":{"ApiKey":"sk-ant-old"}}""");

        Store().SaveWorkspace(new WorkspaceForm(_directory, null, "", null)).Saved.Should().BeTrue();

        Store().Read().AssistantName.Should().BeNull();
        Load()["Anthropic"]!["ApiKey"]!.GetValue<string>().Should().Be("sk-ant-old");
    }

    [Fact]
    public void A_folder_that_does_not_exist_or_a_bad_assistant_name_is_not_saved() {
        Write("{}");

        Store().SaveWorkspace(new WorkspaceForm(Path.Combine(_directory, "no-existe"), null, "", null)).Saved.Should().BeFalse();
        Store().SaveWorkspace(new WorkspaceForm(_directory, "nombre/raro", "", null))
            .Should().Be(new SetupSaveResult(false, UserConfigSetupInput.InvalidAssistantNameMessage));
        Load().ContainsKey("Herdr").Should().BeFalse();
    }

    private SetupProgressStore Store() {
        return new SetupProgressStore(() => ConfigPath, () => [new SetupTool("herdr", "C:/bin/herdr.exe", "herdr"), new SetupTool("claude", null, "claude")]);
    }

    private void Write(string json) {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ConfigPath, json);
    }

    private JsonObject Load() {
        return JsonNode.Parse(File.ReadAllText(ConfigPath))!.AsObject();
    }
}
