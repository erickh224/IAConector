using FluentAssertions;
using IAConector.Abstractions.Agents;
using IAConector.Abstractions.Ai;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Documents;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Knowledge;
using IAConector.Abstractions.Mcp;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.ToolAudit;
using IAConector.Application.Modules.ToolPolicy;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Application.Services.Approvals;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.ChatAssistant;

public class SessionTopicDeliveryTests {

    private const string ForumChatId = "-1009876543210";
    private const string Conversation = ForumChatId + ":45";

    private readonly InMemorySessionTopicMap _map = new();
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrDelegationCoordinator> _coordinator = new();
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly Mock<ISessionAttachmentInbox> _attachments = new();
    private readonly List<string> _replies = [];

    public SessionTopicDeliveryTests() {
        _outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => _replies.Add(m.Text))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Text_in_an_open_session_topic_goes_to_the_session_by_its_terminal() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var session = Session("w3:pF", "term_a");
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", "corre los tests", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", session, false, 0));

        await CreateSut().HandleInboundAsync(Message("corre los tests"));

        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", "corre los tests", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Theory]
    [InlineData(SessionTopicState.Closed)]
    [InlineData(SessionTopicState.DeletedByUser)]
    [InlineData(SessionTopicState.Silenced)]
    public async Task Text_in_a_topic_that_is_not_open_is_not_delivered_to_any_session(SessionTopicState state) {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", state, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pD", "term_z"));

        await CreateSut().HandleInboundAsync(Message("borra todo"));

        _coordinator.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("está cerrada");
    }

    [Fact]
    public async Task Text_in_the_topic_of_a_terminal_that_is_gone_is_not_delivered_to_whoever_reuses_its_pane() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pD", "term_z"));

        await CreateSut().HandleInboundAsync(Message("borra todo"));

        _coordinator.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("No encuentro abierta");
    }

    [Fact]
    public async Task File_in_an_open_session_topic_goes_to_the_session_inbox_by_its_terminal() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        var message = WithAttachment(null);
        _attachments.Setup(x => x.AcceptAsync(message, "term_a", It.IsAny<CancellationToken>())).ReturnsAsync("📤 Enviado.");

        await CreateSut().HandleInboundAsync(message);

        _attachments.Verify(x => x.AcceptAsync(message, "term_a", It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task Text_after_an_album_reaches_the_agent_after_the_album() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var session = Session("w3:pF", "term_a");
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var order = new List<string>();
        _attachments.Setup(x => x.FlushPendingAsync(ChatChannel.Telegram, Conversation, It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("album"))
            .Returns(Task.CompletedTask);
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", "¿qué ves?", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("text"))
            .ReturnsAsync(new HerdrDelegationTicket("d1", session, false, 0));

        await CreateSut().HandleInboundAsync(Message("¿qué ves?"));

        order.Should().Equal("album", "text");
    }

    [Fact]
    public async Task Album_item_waiting_for_the_rest_gets_no_reply_yet() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        _attachments.Setup(x => x.AcceptAsync(It.IsAny<InboundChatMessage>(), "term_a", It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);

        var outbound = await CreateSut().HandleInboundAsync(WithAttachment("revisa"));

        outbound.Should().BeNull();
        _replies.Should().BeEmpty();
    }

    [Fact]
    public async Task File_in_a_closed_topic_is_not_saved_for_any_session() {
        await _map.SaveAsync("Telegram", ForumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Closed, TerminalId: "term_a"));

        await CreateSut().HandleInboundAsync(WithAttachment("revisa"));

        _attachments.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("está cerrada");
    }

    private static InboundChatMessage WithAttachment(string? caption) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = Conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = "1001" },
            Text = caption,
            Attachments = [new ChatAttachment { ExternalMediaId = "p1", MimeType = "image/jpeg" }]
        };
    }

    private ChatAssistantAppService CreateSut() {
        var manager = new Mock<IChatAssistantManager>();
        manager.Setup(x => x.ShouldProcess(It.IsAny<InboundChatMessage>())).Returns(true);
        var access = new Mock<IChatAccessAppService>();
        access.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatAccessDecision.Allow(ChatRoles.Owner, Guid.NewGuid()));
        var user = new Mock<ICurrentChatUser>();
        user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = ForumChatId };
        var resolver = new ConversationScopeResolver(_map, _sessions.Object, new StaticOptions<TelegramForumOptions>(forum), NullLogger<ConversationScopeResolver>.Instance);

        return new ChatAssistantAppService(
            manager.Object,
            access.Object,
            Mock.Of<IAgentSessionManager>(),
            Mock.Of<IChatCommandManager>(),
            Mock.Of<IMcpServerManager>(),
            Mock.Of<IClaudeClient>(),
            Mock.Of<IDocumentTextExtractor>(),
            Mock.Of<ILocalKnowledgeStore>(),
            Mock.Of<IAgentPlaybookLoader>(),
            Mock.Of<IMcpLocalToolProvider>(),
            Mock.Of<IToolPolicyManager>(),
            Mock.Of<IApprovalGate>(),
            Mock.Of<ILocalAgentRunner>(),
            Mock.Of<IWorkspaceCatalogManager>(),
            Mock.Of<IAgentTaskSessionTracker>(),
            Mock.Of<IToolAuditManager>(),
            Mock.Of<IAgentModeManager>(),
            Microsoft.Extensions.Options.Options.Create(new AgentModeOptions()),
            _sessions.Object,
            _coordinator.Object,
            resolver,
            Microsoft.Extensions.Options.Options.Create(new HerdrSessionsOptions { Enabled = true, DirectTopicMessages = true }),
            user.Object,
            [],
            [_outbound.Object],
            [],
            [],
            _attachments.Object,
            Microsoft.Extensions.Options.Options.Create(new ChatAssistantOptions()),
            NullLogger<ChatAssistantAppService>.Instance);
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

    private static HerdrSession Session(string paneId, string terminalId) {
        return new HerdrSession(4, new HerdrAgent(paneId, "w3", "w3:t1", "claude", "idle", "Claude Code", @"C:\src", false, TerminalId: terminalId), "Soportes", true);
    }
}
