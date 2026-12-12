using AwesomeAssertions;
using IAConector.Abstractions.Agents;
using IAConector.Abstractions.Ai;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Documents;
using IAConector.Abstractions.Knowledge;
using IAConector.Abstractions.Mcp;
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
using IAConector.Domain.Models;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.ChatCommands;
using Microsoft.Extensions.Logging;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatAssistant;

public sealed class AnthropicFailureReplyTests {

    private readonly Mock<IClaudeClient> _claude = new();
    private readonly Mock<IChatAssistantManager> _manager = new();
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly RecordingLogger _logger = new();
    private readonly List<string> _replies = [];

    public AnthropicFailureReplyTests() {
        _claude.SetupGet(x => x.IsConfigured).Returns(true);
        _manager.Setup(x => x.ShouldProcess(It.IsAny<InboundChatMessage>())).Returns(true);
        _outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => _replies.Add(m.Text))
            .Returns(Task.CompletedTask);
    }

    [Theory]
    [InlineData(ClaudeApiFailure.Billing, "La cuenta de Anthropic no tiene saldo: carga créditos en console.anthropic.com o quita la clave para usar solo las sesiones de herdr.")]
    [InlineData(ClaudeApiFailure.Authentication, "Anthropic no aceptó la clave")]
    [InlineData(ClaudeApiFailure.PermissionDenied, "no tiene permiso")]
    [InlineData(ClaudeApiFailure.RateLimited, "limitando las consultas")]
    [InlineData(ClaudeApiFailure.Overloaded, "sobrecargado")]
    [InlineData(ClaudeApiFailure.ServiceError, "problema de su lado")]
    [InlineData(ClaudeApiFailure.NotConfigured, "No hay una clave de Anthropic")]
    public async Task Each_known_anthropic_failure_gets_a_short_reply(ClaudeApiFailure failure, string expected) {
        Fails(new ClaudeApiException(failure, "Claude API error (400): {}", 400, "invalid_request_error", "req_123"));

        var reply = await Service().HandleInboundAsync(Message());

        reply!.Text.Should().Contain(expected);
        _replies.Should().ContainSingle().Which.Should().Contain(expected);
    }

    [Fact]
    public async Task A_known_failure_is_logged_once_with_its_request_id_and_without_a_stack_trace() {
        Fails(new ClaudeApiException(ClaudeApiFailure.Billing, "Claude API error (400): {}", 400, "invalid_request_error", "req_123"));

        await Service().HandleInboundAsync(Message());

        _logger.Entries.Should().ContainSingle(e => e.Level >= LogLevel.Warning).Which.Should().Match<(LogLevel Level, string Text, Exception? Error)>(e =>
            e.Level == LogLevel.Warning && e.Text.Contains("req_123") && e.Text.Contains("Billing") && e.Error == null);
    }

    [Fact]
    public async Task An_unknown_api_error_keeps_the_generic_reply() {
        Fails(new ClaudeApiException(ClaudeApiFailure.Other, "Claude API error (400): {}", 400, "invalid_request_error", "req_1"));

        var reply = await Service().HandleInboundAsync(Message());

        reply!.Text.Should().StartWith("Ocurrió un error");
    }

    private void Fails(ClaudeApiException error) {
        _claude.Setup(x => x.CompleteAsync(It.IsAny<ClaudeRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
    }

    private ChatAssistantAppService Service() {
        var access = new Mock<IChatAccessAppService>();
        access.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatAccessDecision.Allow(ChatRoles.Owner, Guid.NewGuid()));
        var commands = new Mock<IChatCommandManager>();
        commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(ChatCommandResult.NotCommand);
        var conversations = new Mock<IAgentSessionManager>();
        conversations.Setup(x => x.GetOrCreateActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentSession { Id = Guid.NewGuid(), Channel = "Telegram", ConversationId = "1001" });
        conversations.Setup(x => x.GetHistoryAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var mcp = new Mock<IMcpServerManager>();
        mcp.Setup(x => x.GetTurnServersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new McpTurnServers([], []));
        var localTools = new Mock<IMcpLocalToolProvider>();
        localTools.Setup(x => x.ListToolsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var workspaces = new Mock<IWorkspaceCatalogManager>();
        workspaces.Setup(x => x.ListRepositories()).Returns([]);

        return new ChatAssistantAppService(
            _manager.Object,
            access.Object,
            conversations.Object,
            commands.Object,
            mcp.Object,
            _claude.Object,
            Mock.Of<IDocumentTextExtractor>(),
            Mock.Of<ILocalKnowledgeStore>(),
            Mock.Of<IAgentPlaybookLoader>(),
            localTools.Object,
            Mock.Of<IToolPolicyManager>(),
            Mock.Of<IApprovalGate>(),
            Mock.Of<ILocalAgentRunner>(),
            workspaces.Object,
            Mock.Of<IAgentTaskSessionTracker>(),
            Mock.Of<IToolAuditManager>(),
            Mock.Of<IAgentModeManager>(),
            MsOptions.Create(new AgentModeOptions()),
            Mock.Of<IHerdrSessionManager>(),
            Mock.Of<IHerdrDelegationCoordinator>(),
            new GeneralOnly(),
            MsOptions.Create(new HerdrSessionsOptions()),
            Mock.Of<ICurrentChatUser>(),
            [],
            [_outbound.Object],
            [],
            [],
            [],
            [],
            Mock.Of<ISessionAttachmentInbox>(),
            new NoUnboundTopics(),
            MsOptions.Create(new ChatAssistantOptions()),
            _logger);
    }

    private static InboundChatMessage Message() {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = "1001",
            Sender = new ChatUser { Id = "1001" },
            Text = "¿qué hora es en Tokio?"
        };
    }

    private sealed class GeneralOnly : IConversationScopeResolver {
        public Task<IConversationScope> ResolveAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
            return Task.FromResult<IConversationScope>(GeneralConversationScope.Instance);
        }
    }

    private sealed class RecordingLogger : ILogger<ChatAssistantAppService> {
        public List<(LogLevel Level, string Text, Exception? Error)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
