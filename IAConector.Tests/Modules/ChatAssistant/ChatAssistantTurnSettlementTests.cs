using System.Runtime.CompilerServices;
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
using IAConector.Application.Modules.ToolAudit;
using IAConector.Application.Modules.ToolAudit.Dtos;
using IAConector.Application.Modules.ToolPolicy;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Application.Services.Approvals;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatAssistant;

/// <summary>Lo que pasa después de que el trabajo de un turno ya corrió no puede hacerlo fallar: fallar devuelve el job a la cola.</summary>
public sealed class ChatAssistantTurnSettlementTests {

    private readonly Mock<IChatAssistantManager> _manager = new();
    private readonly Mock<IChatAccessAppService> _access = new();
    private readonly Mock<IChatCommandManager> _commands = new();
    private readonly Mock<IAgentModeManager> _agentMode = new();
    private readonly Mock<ILocalAgentRunner> _localAgent = new();
    private readonly Mock<IToolAuditManager> _toolAudit = new();
    private readonly Mock<IChatOutboundClient> _outbound = new();

    public ChatAssistantTurnSettlementTests() {
        _manager.Setup(x => x.ShouldProcess(It.IsAny<InboundChatMessage>())).Returns(true);
        _access.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatAccessDecision.Allow(ChatRoles.Owner, Guid.NewGuid()));
        _outbound.Setup(x => x.Channel).Returns(ChatChannel.Telegram);
        _commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(ChatCommandResult.NotCommand);
    }

    [Fact]
    public async Task Agent_mode_turn_that_ran_does_not_fail_when_saving_auditing_and_replying_fail() {
        AgentModeOn(new AgentEvent { Kind = AgentEventKind.Completed, SessionId = "s1", Text = "Hecho y commiteado." });
        _agentMode.Setup(x => x.UpdateSessionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("la base no responde"));
        _toolAudit.Setup(x => x.RecordAsync(It.IsAny<ToolExecutionAuditEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("la base no responde"));
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Bad Request: message to be replied not found"));

        var reply = await Service().HandleInboundAsync(Message());

        reply!.Text.Should().Be("Hecho y commiteado.");
        _localAgent.Verify(x => x.RunAsync(It.IsAny<AgentTaskRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Agent_mode_turn_cut_by_shutdown_still_propagates_the_cancellation_so_it_resumes_after_restart() {
        using var cts = new CancellationTokenSource();
        AgentModeOn(new AgentEvent { Kind = AgentEventKind.Completed, Text = "no llega" }, cancelBefore: cts);

        var act = () => Service().HandleInboundAsync(Message(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Normal_turn_that_failed_does_not_escape_when_marking_the_interaction_failed_also_fails() {
        _manager.Setup(x => x.MarkFailedAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("la base no responde"));
        var message = Message(new ChatAttachment { ExternalMediaId = "f1", MimeType = "application/pdf" });

        var reply = await Service().HandleInboundAsync(message);

        reply!.Text.Should().StartWith("Ocurrió un error");
    }

    private void AgentModeOn(AgentEvent result, CancellationTokenSource? cancelBefore = null) {
        _agentMode.Setup(x => x.IsEnabledAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _localAgent.Setup(x => x.RunAsync(It.IsAny<AgentTaskRequest>(), It.IsAny<CancellationToken>()))
            .Returns((AgentTaskRequest _, CancellationToken token) => Events(result, cancelBefore, token));
    }

    private static async IAsyncEnumerable<AgentEvent> Events(AgentEvent result, CancellationTokenSource? cancelBefore, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
        await Task.Yield();
        if(cancelBefore != null) {
            await cancelBefore.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }

        yield return result;
    }

    private ChatAssistantAppService Service() {
        return new ChatAssistantAppService(
            _manager.Object,
            _access.Object,
            Mock.Of<IAgentSessionManager>(),
            _commands.Object,
            Mock.Of<IMcpServerManager>(),
            Mock.Of<IClaudeClient>(x => x.IsConfigured),
            Mock.Of<IDocumentTextExtractor>(),
            Mock.Of<ILocalKnowledgeStore>(),
            Mock.Of<IAgentPlaybookLoader>(),
            Mock.Of<IMcpLocalToolProvider>(),
            Mock.Of<IToolPolicyManager>(),
            Mock.Of<IApprovalGate>(),
            _localAgent.Object,
            Mock.Of<IWorkspaceCatalogManager>(),
            Mock.Of<IAgentTaskSessionTracker>(),
            _toolAudit.Object,
            _agentMode.Object,
            MsOptions.Create(new AgentModeOptions { DefaultWorkingDirectory = Path.GetTempPath() }),
            Mock.Of<IHerdrSessionManager>(),
            Mock.Of<IHerdrDelegationCoordinator>(),
            new UnusedScopeResolver(),
            MsOptions.Create(new HerdrSessionsOptions()),
            Mock.Of<ICurrentChatUser>(),
            [],
            [_outbound.Object],
            [],
            [],
            [],
            [],
            Mock.Of<IAConector.Application.Modules.SessionMedia.ISessionAttachmentInbox>(),
            new IAConector.Tests.Modules.ChatCommands.NoUnboundTopics(),
            MsOptions.Create(new ChatAssistantOptions()),
            NullLogger<ChatAssistantAppService>.Instance);
    }

    private static InboundChatMessage Message(params ChatAttachment[] attachments) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = "1001",
            Sender = new ChatUser { Id = "1001" },
            Text = "refactoriza X y haz commit",
            Attachments = attachments
        };
    }

    private sealed class UnusedScopeResolver : IConversationScopeResolver {
        public Task<IConversationScope> ResolveAsync(InboundChatMessage message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
