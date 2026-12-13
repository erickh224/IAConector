using AwesomeAssertions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.Forum;

public class ConversationScopeTests {

    private const string _forumChatId = "-1009876543210";

    [Fact]
    public void A_session_topic_targets_its_terminal_and_falls_back_to_the_pane() {
        new SessionConversationScope("w3:pD", "term_a", "w3 · Soportes", 4).Selector.Should().Be("term_a");
        new SessionConversationScope("w3:pD", "", "w3 · Soportes", 4).Selector.Should().Be("w3:pD");
    }

    [Fact]
    public void A_closed_session_topic_has_no_number() {
        var closed = new SessionConversationScope("w3:pD", "term_a", "w3 · Soportes", 4, closed: true);

        closed.IsClosed.Should().BeTrue();
        closed.Number.Should().BeNull();
    }

    [Fact]
    public async Task Resolver_picks_the_session_of_a_mapped_topic() {
        var map = new InMemorySessionTopicMap();
        await map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open));
        var sessions = new Mock<IHerdrSessionManager>();
        sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session(4, "w3:pD"));

        var scope = await Resolver(map, sessions.Object).ResolveAsync(Message(_forumChatId + ":45", 45));

        scope.Should().BeOfType<SessionConversationScope>().Which.PaneId.Should().Be("w3:pD");
    }

    [Fact]
    public async Task Resolver_finds_the_session_of_a_topic_by_its_terminal_wherever_its_pane_is_now() {
        var map = new InMemorySessionTopicMap();
        await map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var sessions = new Mock<IHerdrSessionManager>();
        sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session(2, "w3:pF", "term_a"));
        sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session(4, "w3:pD", "term_z"));

        var scope = await Resolver(map, sessions.Object).ResolveAsync(Message(_forumChatId + ":45", 45));

        var session = scope.Should().BeOfType<SessionConversationScope>().Subject;
        session.Selector.Should().Be("term_a");
        session.PaneId.Should().Be("w3:pF");
        session.Number.Should().Be(2);
    }

    [Fact]
    public async Task Resolver_never_hands_a_recycled_pane_to_the_topic_of_a_gone_terminal() {
        var map = new InMemorySessionTopicMap();
        await map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var sessions = new Mock<IHerdrSessionManager>();
        sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session(4, "w3:pD", "term_z"));

        var scope = await Resolver(map, sessions.Object).ResolveAsync(Message(_forumChatId + ":45", 45));

        var session = scope.Should().BeOfType<SessionConversationScope>().Subject;
        session.Number.Should().BeNull();
        session.Selector.Should().Be("term_a");
    }

    [Theory]
    [InlineData(SessionTopicState.Closed)]
    [InlineData(SessionTopicState.DeletedByUser)]
    [InlineData(SessionTopicState.Silenced)]
    public async Task Resolver_marks_a_topic_that_is_not_open_as_closed_without_asking_herdr(SessionTopicState state) {
        var map = new InMemorySessionTopicMap();
        await map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "w3 · Soportes", state, TerminalId: "term_a"));
        var sessions = new Mock<IHerdrSessionManager>(MockBehavior.Strict);

        var scope = await Resolver(map, sessions.Object).ResolveAsync(Message(_forumChatId + ":45", 45));

        scope.Should().BeOfType<SessionConversationScope>().Which.IsClosed.Should().BeTrue();
    }

    [Theory]
    [InlineData(_forumChatId, null)]
    [InlineData(_forumChatId + ":99", 99L)]
    [InlineData("1001", null)]
    public async Task Resolver_finds_no_session_outside_a_mapped_topic(string conversationId, long? threadId) {
        var scope = await Resolver(new InMemorySessionTopicMap(), Mock.Of<IHerdrSessionManager>()).ResolveAsync(Message(conversationId, threadId));

        scope.Should().BeNull();
    }

    private static ConversationScopeResolver Resolver(ISessionTopicMap map, IHerdrSessionManager sessions) {
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
        return new ConversationScopeResolver(map, sessions, new StaticOptions<TelegramForumOptions>(forum), NullLogger<ConversationScopeResolver>.Instance);
    }

    private static InboundChatMessage Message(string conversationId, long? threadId) {
        return new InboundChatMessage {
            MessageId = "1",
            Channel = ChatChannel.Telegram,
            ConversationId = conversationId,
            ThreadId = threadId,
            Sender = new ChatUser { Id = "1001" },
            Text = "hola"
        };
    }

    private static HerdrSession Session(int number, string paneId, string terminalId = "") {
        return new HerdrSession(number, new HerdrAgent(paneId, "w3", "w3:t1", "claude", "idle", "Claude Code", @"C:\src", false, TerminalId: terminalId), "Soportes", true);
    }
}
