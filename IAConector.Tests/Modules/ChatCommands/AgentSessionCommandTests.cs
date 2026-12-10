using FluentAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatCommands;

public class AgentSessionCommandTests {

    private const string Conversation = "-1009876543210:45";
    private const string PermissionScreen = "Bash command\n  rm hola.txt\nDo you want to proceed?\n❯ 1. Yes\n  2. Yes, and don't ask again\n  3. No, and tell Claude what to do differently (esc)";

    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrClient> _herdr = new();
    private readonly Mock<ICurrentChatUser> _user = new();
    private readonly TopicScreenSettings _screenSettings = new();
    private readonly List<IReadOnlyList<string>> _sentKeys = [];

    public AgentSessionCommandTests() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        _herdr.Setup(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, keys, _) => _sentKeys.Add(keys))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Si_in_a_topic_rereads_the_screen_and_presses_the_yes_option() {
        Live(Session(status: "blocked"));
        Screen(PermissionScreen);

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        _herdr.Verify(x => x.ReadAsync("w3:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()), Times.Once);
        _sentKeys.Should().ContainSingle().Which.Should().Equal("1");
        reply.Should().Contain("1. Yes").And.Contain("Soportes");
    }

    [Fact]
    public async Task No_presses_the_option_that_says_no_even_when_it_is_not_the_second() {
        Live(Session(status: "blocked"));
        Screen(PermissionScreen);

        await Run(BotCommandCatalog.No, "", Topic());

        _sentKeys.Should().ContainSingle().Which.Should().Equal("3");
    }

    [Fact]
    public async Task Yes_and_no_fall_back_to_the_first_and_last_option() {
        Live(Session(status: "blocked"));
        Screen("¿Qué base uso?\n❯ 1. Postgres\n  2. SQLite\n  3. Ninguna");

        await Run(BotCommandCatalog.Si, "", Topic());
        await Run(BotCommandCatalog.No, "", Topic());

        _sentKeys.Select(k => k.Single()).Should().Equal("1", "3");
    }

    [Fact]
    public async Task Si_is_refused_when_the_session_is_not_waiting_for_an_answer() {
        Live(Session(status: "working"));

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        reply.Should().Contain("no está esperando");
        _herdr.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Si_without_a_recognizable_dialog_sends_nothing() {
        Live(Session(status: "blocked"));
        Screen("algo raro en pantalla");

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        reply.Should().Contain("/pantalla");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Parar_sends_escape_to_the_pane_of_the_topic_session() {
        Live(Session());

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        _herdr.Verify(x => x.SendKeysAsync("w3:p1", It.Is<IReadOnlyList<string>>(k => k.SequenceEqual(new[] { "esc" })), It.IsAny<CancellationToken>()), Times.Once);
        reply.Should().Contain("Esc");
    }

    [Fact]
    public async Task K_sends_only_allowed_keys() {
        Live(Session());

        await Run(BotCommandCatalog.Teclas, "down Enter", Topic());
        var rejected = await Run(BotCommandCatalog.Teclas, "enter ctrl+z", Topic());

        _sentKeys.Should().ContainSingle().Which.Should().Equal("down", "enter");
        rejected.Should().Contain("ctrl+z");
    }

    [Fact]
    public async Task K_without_keys_explains_how_to_use_it() {
        Live(Session());

        var reply = await Run(BotCommandCatalog.Teclas, "", Topic());

        reply.Should().StartWith("Uso: /k");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task In_general_the_first_argument_picks_the_session() {
        _sessions.Setup(x => x.FindAsync("4", It.IsAny<CancellationToken>())).ReturnsAsync(Session());

        await Run(BotCommandCatalog.Teclas, "#4 esc", topic: null);

        _sentKeys.Should().ContainSingle().Which.Should().Equal("esc");
    }

    [Fact]
    public async Task In_general_without_a_number_it_asks_for_one() {
        var reply = await Run(BotCommandCatalog.Parar, "", topic: null);

        reply.Should().StartWith("Uso: /parar <número>");
        _sessions.Verify(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_read_only_session_is_not_written() {
        Live(Session(writable: false));

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        reply.Should().Contain("solo lectura");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_closed_topic_acts_on_no_session() {
        var reply = await Run(BotCommandCatalog.Parar, "", new SessionConversationScope("w3:p1", "term_a", "Soportes", 4, closed: true));

        reply.Should().Contain("cerrada");
        _sessions.Verify(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Only_the_owner_can_use_them() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(false);
        Live(Session());

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        reply.Should().Contain("owner");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Pantalla_shows_as_many_lines_as_the_topic_monitor_says() {
        Live(Session());
        _sessions.Setup(x => x.ReadAsync("term_a", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, int? lines, CancellationToken _) => new HerdrSessionReading(Session(), lines ?? 0, "línea final", false));

        var monitor = await Run(BotCommandCatalog.Monitor, "80", Topic());
        var screen = await Run(BotCommandCatalog.Pantalla, "", Topic());

        monitor.Should().Contain("80");
        screen.Should().Contain("últimas 80 líneas").And.Contain("línea final");
    }

    [Theory]
    [InlineData("5")]
    [InlineData("500")]
    [InlineData("mucho")]
    public async Task Monitor_only_accepts_between_10_and_200_lines(string value) {
        var reply = await Run(BotCommandCatalog.Monitor, value, Topic());

        reply.Should().Contain("entre 10 y 200");
        _screenSettings.LinesFor(Conversation).Should().BeNull();
    }

    private async Task<string> Run(string command, string arguments, SessionConversationScope? topic) {
        var result = await CreateSut().ExecuteAsync(command, arguments, Message("/" + command), topic);
        result.Handled.Should().BeTrue();
        return result.Reply!;
    }

    private void Live(HerdrSession session) {
        _sessions.Setup(x => x.FindAsync(session.Key, It.IsAny<CancellationToken>())).ReturnsAsync(session);
    }

    private void Screen(string text) {
        _herdr.Setup(x => x.ReadAsync("w3:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(text);
    }

    private AgentSessionCommandManager CreateSut() {
        return new AgentSessionCommandManager(
            _sessions.Object,
            _herdr.Object,
            _screenSettings,
            MsOptions.Create(new HerdrSessionsOptions { Enabled = true }),
            _user.Object,
            NullLogger<AgentSessionCommandManager>.Instance);
    }

    private static SessionConversationScope Topic() {
        return new SessionConversationScope("w3:p1", "term_a", "Soportes", 4);
    }

    private static HerdrSession Session(string status = "idle", bool writable = true) {
        return new HerdrSession(4, new HerdrAgent("w3:p1", "w3", "w3:t1", "claude", status, "Claude Code", @"C:\src", false, TerminalId: "term_a"), "Soportes", writable);
    }

    private static InboundChatMessage Message(string text) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = Conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = "1001" },
            Text = text
        };
    }
}
