using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Options;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Services.Http;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatCommands;

public class ChatCommandRoutingTests {

    private const string _forumChatId = "-1009876543210";

    private readonly InMemorySessionTopicMap _map = new();
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IAgentSessionManager> _conversations = new();
    private readonly Mock<ICurrentChatUser> _user = new();
    private readonly RecordingAgentCommands _agentCommands = new();
    private readonly RecordingSessionCreator _creator = new();
    private readonly TopicScreenSettings _screenSettings = new();

    public ChatCommandRoutingTests() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:p1", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a")).Wait();
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session());
    }

    [Theory]
    [InlineData("/help")]
    [InlineData("/start")]
    [InlineData("/mcp")]
    [InlineData("/estado")]
    [InlineData("/compact")]
    [InlineData("/review@mi_bot el PR")]
    [InlineData("//ayuda")]
    public async Task In_a_session_topic_commands_that_are_not_for_the_topic_go_to_the_agent(string text) {
        var result = await CreateSut().TryExecuteAsync(Message(text, threadId: 45));

        result.Should().Be(ChatCommandResult.NotCommand);
        _agentCommands.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task In_general_help_is_the_bot_help() {
        var result = await CreateSut().TryExecuteAsync(Message("/help@mi_bot", threadId: null));

        result.Handled.Should().BeTrue();
        result.Reply.Should().Contain("/agentes").And.Contain("/mcp");
    }

    [Fact]
    public async Task Ayuda_in_a_topic_explains_the_topic_commands() {
        var result = await CreateSut().TryExecuteAsync(Message("/ayuda", threadId: 45));

        result.Reply.Should().Contain("/monitor").And.Contain("//ayuda");
    }

    [Fact]
    public async Task Session_commands_in_a_topic_target_the_topic_session() {
        await CreateSut().TryExecuteAsync(Message("/si@mi_bot", threadId: 45));

        _agentCommands.Calls.Should().ContainSingle().Which.Should().Be((BotCommandCatalog.Si, "", "term_a"));
    }

    [Fact]
    public async Task Nuevo_in_a_topic_is_limpiar_and_does_not_touch_the_assistant_history() {
        await CreateSut().TryExecuteAsync(Message("/nuevo", threadId: 45));

        _agentCommands.Calls.Should().ContainSingle().Which.Command.Should().Be(BotCommandCatalog.Limpiar);
        _conversations.Verify(x => x.CloseActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Nuevo_without_arguments_in_general_resets_the_assistant_history() {
        var result = await CreateSut().TryExecuteAsync(Message("/nuevo", threadId: null));

        result.Reply.Should().Contain("empezamos de cero");
        _conversations.Verify(x => x.CloseActiveAsync("Telegram", _forumChatId, AgentSessionClosedReason.UserCommand, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Nuevo_with_a_folder_in_general_opens_a_session_and_keeps_the_history() {
        var result = await CreateSut().TryExecuteAsync(Message("/nuevo Garantias/Carpeta Carpeta", threadId: null));

        result.Reply.Should().Be("✅ Abrí");
        _creator.Arguments.Should().Equal("Garantias/Carpeta Carpeta");
        _conversations.Verify(x => x.CloseActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Nuevo_with_a_folder_in_a_topic_without_a_session_opens_it_in_that_topic() {
        var result = await CreateSut().TryExecuteAsync(Message("/nuevo repo", threadId: 99));

        result.Reply.Should().Be("✅ Abrí aquí");
        _creator.Arguments.Should().BeEmpty();
        _creator.InTopic.Should().ContainSingle().Which.Should().Be(("repo", new ForumTopicTarget(99, null)));
    }

    [Fact]
    public async Task In_general_session_commands_keep_their_number_argument() {
        await CreateSut().TryExecuteAsync(Message("/k 3 esc", threadId: null));

        _agentCommands.Calls.Should().ContainSingle().Which.Should().Be((BotCommandCatalog.Teclas, "3 esc", null));
    }

    [Fact]
    public async Task Leer_in_a_topic_shows_the_lines_set_with_monitor() {
        var conversation = new ChatAddress(_forumChatId, 45).ToString();
        _screenSettings.Set(conversation, 80);
        _sessions.Setup(x => x.ReadAsync("term_a", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, int? lines, CancellationToken _) => new HerdrSessionReading(Session(), lines ?? 0, "pantalla", false));

        var result = await CreateSut().TryExecuteAsync(Message("/leer", threadId: 45));

        _sessions.Verify(x => x.ReadAsync("term_a", 80, It.IsAny<CancellationToken>()), Times.Once);
        result.Reply.Should().Contain("últimas 80 líneas");
    }

    [Fact]
    public async Task Text_that_is_not_a_command_is_left_alone() {
        var result = await CreateSut().TryExecuteAsync(Message("corre los tests", threadId: 45));

        result.Should().Be(ChatCommandResult.NotCommand);
    }

    private ChatCommandManager CreateSut() {
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
        var resolver = new ConversationScopeResolver(_map, _sessions.Object, new StaticOptions<TelegramForumOptions>(forum), NullLogger<ConversationScopeResolver>.Instance);
        return new ChatCommandManager(
            _conversations.Object,
            Mock.Of<IMcpServerManager>(),
            Mock.Of<IMcpOAuthFlowCache>(),
            Mock.Of<IInboundHttpGate>(),
            Mock.Of<IAgentModeManager>(),
            _sessions.Object,
            Mock.Of<IHerdrDelegationCoordinator>(),
            resolver,
            _agentCommands,
            _creator,
            new UnboundTopicFixture { Map = _map, Sessions = _sessions, Creator = _creator }.Create(),
            Mock.Of<IAccessAdminManager>(),
            _screenSettings,
            MsOptions.Create(new McpOptions()),
            MsOptions.Create(new HerdrSessionsOptions { Enabled = true, DirectTopicMessages = true }),
            _user.Object,
            NullLogger<ChatCommandManager>.Instance);
    }

    private static InboundChatMessage Message(string text, long? threadId) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = new ChatAddress(_forumChatId, threadId).ToString(),
            ThreadId = threadId,
            Sender = new ChatUser { Id = "1001" },
            Text = text
        };
    }

    private static HerdrSession Session() {
        return new HerdrSession(4, new HerdrAgent("w3:p1", "w3", "w3:t1", "claude", "idle", "Claude Code", @"C:\src", false, TerminalId: "term_a"), "Soportes", true);
    }

    private sealed class RecordingAgentCommands : IAgentSessionCommandManager {
        public List<(string Command, string Arguments, string? Selector)> Calls { get; } = [];

        public Task<ChatCommandResult> ExecuteAsync(string command, string arguments, InboundChatMessage message, SessionConversationScope? topic, CancellationToken cancellationToken = default) {
            Calls.Add((command, arguments, topic?.Selector));
            return Task.FromResult(ChatCommandResult.Text("ok"));
        }

        public Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
            return Task.FromResult(new ChatButtonOutcome("ok", null));
        }
    }
}
