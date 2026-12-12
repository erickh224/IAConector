using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Desktop;

public sealed class UserSetupServiceTests : IDisposable {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_directory, "config.json");

    public void Dispose() {
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Saving_writes_exactly_what_the_command_line_setup_writes() {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ConfigPath, """{"Custom":{"Keep":true},"Herdr":{"WritableMode":"Names","WritableSessionNames":["api"]}}""");
        var tools = new List<SetupTool> { new("herdr", "C:/bin/herdr.exe", "herdr"), new("claude", null, "claude") };
        var handler = new TelegramStub();
        var service = new UserSetupService(new TelegramSetupClient(new HttpClient(handler)), () => ConfigPath, () => tools);

        var bot = await service.UseNewBotAsync($"  {_token} ");
        var chats = await service.SearchChatsAsync();
        var saved = await service.SaveAsync(new SetupForm(5005, "Ana", -1001, _directory, "", "Hermes", " sk-ant-1 "));

        bot.Bot!.Username.Should().Be("MiConectorBot");
        chats.Detection!.ForumGroup!.ChatId.Should().Be(-1001);
        saved.Should().Be(new SetupSaveResult(true, null));
        var expected = UserConfigSetup.Apply(
            JsonNode.Parse("""{"Custom":{"Keep":true},"Herdr":{"WritableMode":"Names","WritableSessionNames":["api"]}}""")!.AsObject(),
            new UserConfigSetupAnswers(_token, "MiConectorBot", 5005, "Ana", -1001, Path.TrimEndingDirectorySeparator(Path.GetFullPath(_directory)), null, "C:/bin/herdr.exe", null, "sk-ant-1", KeepWritableSessions: true, AssistantName: "Hermes"));
        JsonNode.DeepEquals(UserConfigFile.Load(ConfigPath), expected).Should().BeTrue();
        handler.Bodies.Last().Should().Contain("\"offset\":8").And.Contain("\"timeout\":0");
    }

    [Fact]
    public async Task Pairing_saves_the_bot_first_and_the_folder_and_assistant_later_without_touching_the_rest() {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ConfigPath, """{"ChatAccess":{"Owners":[{"Channel":"Telegram","ExternalUserId":"5005"}]},"Telegram":{"Mode":"Forum","ForumChatId":"-1001"}}""");
        var tools = new List<SetupTool> { new("herdr", "C:/bin/herdr.exe", "herdr"), new("claude", null, "claude") };
        var service = new UserSetupService(new TelegramSetupClient(new HttpClient(new TelegramStub())), () => ConfigPath, () => tools);

        (await service.SaveBotAsync()).Problem.Should().Be("Primero valida el bot.");
        await service.UseNewBotAsync(_token);
        (await service.SaveBotAsync()).Saved.Should().BeTrue();
        (await service.SaveWorkspaceAsync(_directory, "Hermes")).Saved.Should().BeTrue();

        var config = UserConfigFile.Load(ConfigPath);
        config["Telegram"]!["BotToken"]!.GetValue<string>().Should().Be(_token);
        config["Telegram"]!["BotUsername"]!.GetValue<string>().Should().Be("MiConectorBot");
        config["Telegram"]!["ForumChatId"]!.GetValue<string>().Should().Be("-1001");
        UserConfigSetup.HasOwners(config).Should().BeTrue();
        config["Herdr"]!["AllowedRootPath"]!.GetValue<string>().Should().Be(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_directory)));
        config["Herdr"]!["ExecutablePath"]!.GetValue<string>().Should().Be("C:/bin/herdr.exe");
        config["Herdr"]!["WritableMode"]!.GetValue<string>().Should().Be("Names");
        UserConfigSetup.SavedAssistantName(config).Should().Be("Hermes");
    }

    [Fact]
    public async Task Saving_refuses_a_missing_folder_and_an_invalid_assistant_name_without_touching_the_file() {
        var service = new UserSetupService(new TelegramSetupClient(new HttpClient(new TelegramStub())), () => ConfigPath, () => []);
        await service.UseNewBotAsync(_token);
        await service.SearchChatsAsync();

        var noFolder = await service.SaveAsync(new SetupForm(5005, null, null, Path.Combine(_directory, "no-existe"), "", "Hermes", null));
        Directory.CreateDirectory(_directory);
        var badName = await service.SaveAsync(new SetupForm(5005, null, null, _directory, "", "no/vale", null));

        noFolder.Problem.Should().StartWith("No existe la carpeta");
        badName.Problem.Should().Be(UserConfigSetupInput.InvalidAssistantNameMessage);
        File.Exists(ConfigPath).Should().BeFalse();
    }

    [Fact]
    public async Task Nothing_is_saved_before_the_bot_is_validated() {
        var service = new UserSetupService(new TelegramSetupClient(new HttpClient(new TelegramStub())), () => ConfigPath, () => []);

        var result = await service.SaveAsync(new SetupForm(1, null, null, _directory, "", "Hermes", null));

        result.Saved.Should().BeFalse();
        File.Exists(ConfigPath).Should().BeFalse();
    }

    private sealed class TelegramStub : HttpMessageHandler {

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Bodies.Add(request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            var body = request.RequestUri!.AbsolutePath.EndsWith("/getMe", StringComparison.Ordinal)
                ? """{"ok":true,"result":{"id":123456789,"is_bot":true,"first_name":"Conector","username":"MiConectorBot"}}"""
                : """{"ok":true,"result":[{"update_id":7,"message":{"from":{"id":5005,"first_name":"Ana"},"chat":{"id":-1001,"type":"supergroup","is_forum":true,"title":"Equipo"}}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}