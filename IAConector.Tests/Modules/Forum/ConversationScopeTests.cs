using FluentAssertions;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Chat.Models;
using Maxxa.Shared.Abstractions.Herdr;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.Forum;

public class ConversationScopeTests {

    private const string ForumChatId = "-1009876543210";

    private readonly SessionConversationScope _session = new("w3:pD", "w3 · Soportes", number: 4);

    [Fact]
    public void Session_scope_fills_in_its_own_session_when_none_is_given() {
        _session.ResolveSession(HerdrClaudeTools.DelegateTask, null).Should().Be("w3:pD");
        _session.ResolveSession(HerdrClaudeTools.ReadSession, " ").Should().Be("w3:pD");
    }

    [Theory]
    [InlineData("4")]
    [InlineData("W3:PD")]
    public void Session_scope_accepts_its_own_number_or_pane(string requested) {
        _session.ResolveSession(HerdrClaudeTools.CloseSession, requested).Should().Be("w3:pD");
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
        _session.PromptAddendum.Should().Contain("w3 · Soportes").And.Contain("session='w3:pD'");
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
        var requester = new HerdrRequester(ChatChannel.Telegram, ForumChatId + ":45", "1001");
        coordinator.Setup(x => x.DelegateAsync("w3:pD", "corre los tests", requester, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", Session(4, "w3:pD"), false, 0));
        var context = new HerdrToolContext(Mock.Of<IHerdrSessionManager>(), coordinator.Object, requester, _session);

        await HerdrClaudeTools.ExecuteAsync(context, new ClaudeToolCall { Id = "t1", Name = HerdrClaudeTools.DelegateTask, InputJson = """{"instruction":"corre los tests"}""" }, CancellationToken.None);

        coordinator.Verify(x => x.DelegateAsync("w3:pD", "corre los tests", requester, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Resolver_picks_the_session_of_a_mapped_topic() {
        var map = new InMemorySessionTopicMap();
        await map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open));
        var sessions = new Mock<IHerdrSessionManager>();
        sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session(4, "w3:pD"));

        var scope = await Resolver(map, sessions.Object).ResolveAsync(Message(ForumChatId + ":45", 45));

        scope.Should().BeOfType<SessionConversationScope>().Which.PaneId.Should().Be("w3:pD");
    }

    [Theory]
    [InlineData(ForumChatId, null)]
    [InlineData(ForumChatId + ":99", 99L)]
    [InlineData("1001", null)]
    public async Task Resolver_falls_back_to_general(string conversationId, long? threadId) {
        var scope = await Resolver(new InMemorySessionTopicMap(), Mock.Of<IHerdrSessionManager>()).ResolveAsync(Message(conversationId, threadId));

        scope.Should().BeSameAs(GeneralConversationScope.Instance);
    }

    private static ConversationScopeResolver Resolver(ISessionTopicMap map, IHerdrSessionManager sessions) {
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = ForumChatId };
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

    private static HerdrSession Session(int number, string paneId) {
        return new HerdrSession(number, new HerdrAgent(paneId, "w3", "w3:t1", "claude", "idle", "Claude Code", @"C:\src", false), "Soportes", true);
    }
}
