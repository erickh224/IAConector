using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramCommandMenuPublisherTests {

    private const string _forumChatId = "-1009876543210";

    private static readonly IReadOnlyList<TelegramBotCommand> _privateMenu = [new("ayuda", "Esta ayuda")];
    private static readonly IReadOnlyList<TelegramBotCommand> _forumMenu = [new("ayuda", "Esta ayuda"), new("monitor", "Líneas de /pantalla")];
    private static readonly IReadOnlyList<TelegramBotCommand> _ownerMenu = [new("ayuda", "Esta ayuda"), new("acceso", "Quién usa el bot"), new("version", "La versión de IAConector que está corriendo")];

    private readonly Mock<ITelegramBotApi> _botApi = new();
    private readonly List<(int Count, string? ChatId)> _published = [];

    public TelegramCommandMenuPublisherTests() {
        _botApi.Setup(x => x.SetMyCommandsAsync(It.IsAny<IReadOnlyList<TelegramBotCommand>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<TelegramBotCommand>, string?, CancellationToken>((menu, chat, _) => _published.Add((menu.Count, chat)))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Publishes_the_private_menu_for_every_chat_and_the_full_one_for_the_forum() {
        var published = await Publisher(forum: true).PublishAsync(_privateMenu, _forumMenu, _ownerMenu, [], CancellationToken.None);

        published.Should().BeTrue();
        _published.Should().Equal((1, null), (2, _forumChatId));
    }

    [Fact]
    public async Task Without_a_forum_only_the_private_menu_is_published() {
        await Publisher(forum: false).PublishAsync(_privateMenu, _forumMenu, _ownerMenu, [], CancellationToken.None);

        _published.Should().Equal((1, null));
    }

    [Fact]
    public async Task Each_owner_gets_the_owner_menu_in_their_private_chat() {
        var published = await Publisher(forum: false).PublishAsync(_privateMenu, _forumMenu, _ownerMenu, ["1001", "1002"], CancellationToken.None);

        published.Should().BeTrue();
        _published.Should().Equal((1, null), (3, "1001"), (3, "1002"));
    }

    [Fact]
    public async Task A_failure_is_retried_and_then_given_up_without_throwing() {
        _botApi.Setup(x => x.SetMyCommandsAsync(It.IsAny<IReadOnlyList<TelegramBotCommand>>(), null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("caído"));

        var published = await Publisher(forum: false).PublishAsync(_privateMenu, _forumMenu, _ownerMenu, [], CancellationToken.None);

        published.Should().BeFalse();
        _botApi.Verify(x => x.SetMyCommandsAsync(It.IsAny<IReadOnlyList<TelegramBotCommand>>(), null, It.IsAny<CancellationToken>()), Times.Exactly(TelegramCommandMenuPublisher.MaxAttempts));
    }

    [Fact]
    public async Task Nothing_is_published_while_Telegram_is_off() {
        var publisher = new TelegramCommandMenuPublisher(_botApi.Object, new StaticOptions<TelegramOptions>(new TelegramOptions { Enabled = false }),
            new StaticOptions<TelegramForumOptions>(new TelegramForumOptions()), TimeProvider.System, NullLogger<TelegramCommandMenuPublisher>.Instance);

        (await publisher.PublishAsync(_privateMenu, _forumMenu, _ownerMenu, [], CancellationToken.None)).Should().BeFalse();
        _published.Should().BeEmpty();
    }

    [Fact]
    public async Task The_request_uses_the_chat_scope_for_the_forum() {
        var handler = new RecordingHandler();
        var api = new TelegramBotApi(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" }));

        await api.SetMyCommandsAsync(_forumMenu, _forumChatId);
        await api.SetMyCommandsAsync(_privateMenu, null);

        handler.Bodies[0].GetProperty("scope").GetProperty("type").GetString().Should().Be("chat");
        handler.Bodies[0].GetProperty("scope").GetProperty("chat_id").GetString().Should().Be(_forumChatId);
        handler.Bodies[0].GetProperty("commands")[1].GetProperty("command").GetString().Should().Be("monitor");
        handler.Bodies[1].GetProperty("scope").GetProperty("type").GetString().Should().Be("default");
    }

    private TelegramCommandMenuPublisher Publisher(bool forum) {
        var forumOptions = forum ? new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId } : new TelegramForumOptions();
        return new TelegramCommandMenuPublisher(_botApi.Object, new StaticOptions<TelegramOptions>(new TelegramOptions { Enabled = true, BotToken = "t" }),
            new StaticOptions<TelegramForumOptions>(forumOptions), TimeProvider.System, NullLogger<TelegramCommandMenuPublisher>.Instance) { RetryDelay = TimeSpan.Zero };
    }

    private sealed class RecordingHandler : HttpMessageHandler {
        public List<JsonElement> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Bodies.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true,"result":true}""") };
        }
    }
}
