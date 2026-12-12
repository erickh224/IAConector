using AwesomeAssertions;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Ai;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.Forum;

public class ConversationScopeTests {

    private const string _forumChatId = "-1009876543210";

    private readonly SessionConversationScope _session = new("w3:pD", "term_a", "w3 · Soportes", number: 4);

    [Fact]
    public void Session_scope_fills_in_its_own_session_when_none_is_given() {
        _session.ResolveSession(HerdrClaudeTools.DelegateTask, null).Should().Be("term_a");
        _session.ResolveSession(HerdrClaudeTools.ReadSession, " ").Should().Be("term_a");
    }

    [Theory]
    [InlineData("4")]
    [InlineData("#4")]
    [InlineData("W3:PD")]
    [InlineData("term_a")]
    public void Session_scope_accepts_its_own_number_pane_or_terminal_and_targets_the_terminal(string requested) {
        _session.ResolveSession(HerdrClaudeTools.CloseSession, requested).Should().Be("term_a");
    }

    [Fact]
    public void Legacy_session_scope_without_terminal_targets_the_pane() {
        new SessionConversationScope("w3:pD", "", "w3 · Soportes", 4).ResolveSession(HerdrClaudeTools.DelegateTask, null).Should().Be("w3:pD");
    }

    [Fact]
    public void Closed_session_scope_refuses_to_act_on_its_session_but_still_reads_others() {
        var closed = new SessionConversationScope("w3:pD", "term_a", "w3 · Soportes", 4, closed: true);

        var write = () => closed.ResolveSession(HerdrClaudeTools.DelegateTask, null);
        var read = () => closed.ResolveSession(HerdrClaudeTools.ReadSession, "w3:pD");

        write.Should().Throw<InvalidOperationException>().WithMessage("*está cerrada*");
        read.Should().Throw<InvalidOperationException>().WithMessage("*está cerrada*");
        closed.ResolveSession(HerdrClaudeTools.ReadSession, "2").Should().Be("2");
        closed.Number.Should().BeNull();
        closed.PromptAddendum.Should().Contain("ya está cerrada");
    }

    [Fact]
    public void Session_scope_refuses_writing_to_another_session() {
        var act = () => _session.ResolveSession(HerdrClaudeTools.DelegateTask, "2");

        act.Should().Throw<InvalidOperationException>().WithMessage("*tema General*");
    }

    [Fact]
    public void Session_scope_still_reads_other_sessions() {
        _session.ResolveSession(HerdrClaudeTools.ReadSession, "2").Should().Be("2");
    }

    [Fact]
    public void Session_scope_leaves_new_sessions_to_the_general_topic() {
        var act = () => _session.EnsureAllowed(HerdrClaudeTools.CreateSession);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Session_scope_tells_the_model_which_session_it_is() {
        _session.PromptAddendum.Should().Contain("w3 · Soportes").And.Contain("session='term_a'");
    }

    [Fact]
    public void General_scope_keeps_requiring_the_session() {
        var act = () => GeneralConversationScope.Instance.ResolveSession(HerdrClaudeTools.DelegateTask, null);

        act.Should().Throw<InvalidOperationException>();
        GeneralConversationScope.Instance.PromptAddendum.Should().BeNull();
    }

    [Fact]
    public async Task Delegating_from_a_session_topic_goes_to_that_session_without_asking_its_number() {
        var coordinator = new Mock<IHerdrDelegationCoordinator>();
        var requester = new HerdrRequester(ChatChannel.Telegram, _forumChatId + ":45", "1001");
        coordinator.Setup(x => x.DelegateAsync("term_a", "corre los tests", requester, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", Session(4, "w3:pD"), false, 0));
        var context = new HerdrToolContext(Mock.Of<IHerdrSessionManager>(), coordinator.Object, requester, _session);

        await HerdrClaudeTools.ExecuteAsync(context, new ClaudeToolCall { Id = "t1", Name = HerdrClaudeTools.DelegateTask, InputJson = """{"instruction":"corre los tests"}""" }, CancellationToken.None);

        coordinator.Verify(x => x.DelegateAsync("term_a", "corre los tests", requester, It.IsAny<CancellationToken>()), Times.Once);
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
    public async Task Resolver_falls_back_to_general(string conversationId, long? threadId) {
        var scope = await Resolver(new InMemorySessionTopicMap(), Mock.Of<IHerdrSessionManager>()).ResolveAsync(Message(conversationId, threadId));

        scope.Should().BeSameAs(GeneralConversationScope.Instance);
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
