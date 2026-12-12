using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Modules.Mcp.Dtos;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using IAConector.Domain.Services.Security;
using IAConector.Tests.Modules.ChatCommands;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatAssistant;

public class McpConnectHttpGateTests {

    private readonly Mock<IInboundHttpGate> _gate = new();
    private readonly Mock<IMcpServerManager> _mcp = new();
    private readonly Mock<IMcpOAuthFlowCache> _flows = new();
    private readonly Mock<ICurrentChatUser> _user = new();

    public McpConnectHttpGateTests() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        _flows.Setup(x => x.NewFlowId()).Returns("flow1");
    }

    [Fact]
    public async Task Connect_opens_the_port_for_the_flow_lifetime() {
        _gate.Setup(x => x.HoldAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _mcp.Setup(x => x.PrepareOAuthAuthorizationAsync("linear", It.IsAny<string>(), "flow1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new McpOAuthAuthorizationStart { AuthorizationUrl = "https://linear.app/oauth?state=flow1", CodeVerifier = "v" });

        var result = await CreateSut().TryExecuteAsync(Message("/mcp connect linear"));

        result.Reply.Should().Contain("https://linear.app/oauth");
        _gate.Verify(x => x.HoldAsync(IMcpOAuthFlowCache.HttpGateKey("flow1"), IMcpOAuthFlowCache.FlowTtl, It.IsAny<CancellationToken>()), Times.Once);
        _gate.Verify(x => x.Release(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Connect_stops_when_the_port_cannot_be_opened() {
        _gate.Setup(x => x.HoldAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await CreateSut().TryExecuteAsync(Message("/mcp connect linear"));

        result.Reply.Should().Contain("No pude abrir el puerto");
        _mcp.Verify(x => x.PrepareOAuthAuthorizationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Failed_connect_releases_the_port() {
        _gate.Setup(x => x.HoldAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _mcp.Setup(x => x.PrepareOAuthAuthorizationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sin discovery"));

        await CreateSut().TryExecuteAsync(Message("/mcp connect linear"));

        _gate.Verify(x => x.Release(IMcpOAuthFlowCache.HttpGateKey("flow1")), Times.Once);
    }

    private ChatCommandManager CreateSut() {
        return new ChatCommandManager(
            Mock.Of<IAgentSessionManager>(),
            _mcp.Object,
            _flows.Object,
            _gate.Object,
            Mock.Of<IAgentModeManager>(),
            Mock.Of<IHerdrSessionManager>(),
            Mock.Of<IHerdrDelegationCoordinator>(),
            new ConversationScopeResolver(new InMemorySessionTopicMap(), Mock.Of<IHerdrSessionManager>(), new StaticOptions<TelegramForumOptions>(new TelegramForumOptions()), NullLogger<ConversationScopeResolver>.Instance),
            new NoAgentCommands(),
            new NoSessionCreator(),
            new NoUnboundTopics(),
            Mock.Of<IAccessAdminManager>(),
            new TopicScreenSettings(),
            MsOptions.Create(new McpOptions { PublicBaseUrl = "http://localhost:5180" }),
            MsOptions.Create(new HerdrSessionsOptions()),
            _user.Object,
            NullLogger<ChatCommandManager>.Instance);
    }

    private static InboundChatMessage Message(string text) {
        return new InboundChatMessage {
            MessageId = "1",
            Channel = ChatChannel.Telegram,
            ConversationId = "1001",
            Sender = new ChatUser { Id = "1001" },
            Text = text
        };
    }

    private sealed class NoAgentCommands : IAgentSessionCommandManager {
        public Task<ChatCommandResult> ExecuteAsync(string command, string arguments, InboundChatMessage message, SessionConversationScope? topic, CancellationToken cancellationToken = default) {
            throw new InvalidOperationException("No se esperaba un comando de sesión.");
        }

        public Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
            throw new InvalidOperationException("No se esperaba un botón.");
        }
    }

    private sealed class NoSessionCreator : IAgentSessionCreationManager {
        public Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
            throw new InvalidOperationException("No se esperaba abrir una sesión.");
        }

        public Task<ChatCommandResult> CreateInTopicAsync(string arguments, ForumTopicTarget topic, CancellationToken cancellationToken = default) {
            throw new InvalidOperationException("No se esperaba abrir una sesión.");
        }
    }
}
