using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.ChatInbound;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.ChatCommands;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.ChatInbound;

public class ChatInboundTests {

    private const string _forumChatId = "-1009876543210";
    private const string _conversation = _forumChatId + ":45";

    private readonly InMemorySessionTopicMap _map = new();
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrDelegationCoordinator> _coordinator = new();
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly Mock<IChatCommandManager> _commands = new();
    private readonly List<IChatReactions> _reactions = [];
    private readonly List<IChatKeyboardPrompt> _keyboards = [];
    private readonly Mock<ISessionAttachmentInbox> _attachments = new();
    private readonly List<string> _replies = [];
    private readonly UnboundTopicFixture _unbound;
    private string _role = ChatRoles.Owner;

    public ChatInboundTests() {
        _outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => _replies.Add(m.Text))
            .Returns(Task.CompletedTask);
        _commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(ChatCommandResult.NotCommand);
        _unbound = new UnboundTopicFixture { Map = _map, Sessions = _sessions };
        _unbound.Sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Fact]
    public async Task A_group_message_that_does_not_mention_the_bot_is_ignored() {
        var message = new InboundChatMessage { MessageId = "8", Channel = ChatChannel.Telegram, ConversationId = "-100555", Sender = new ChatUser { Id = "1001" }, Text = "hola a todos", IsGroupConversation = true };

        var reply = await CreateSut().HandleInboundAsync(message);

        reply.Should().BeNull();
        _commands.VerifyNoOtherCalls();
        _replies.Should().BeEmpty();
    }

    [Fact]
    public async Task A_message_outside_the_sessions_tells_the_owner_how_to_reach_one() {
        var reply = await CreateSut().HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("no hay una sesión de Claude Code").And.Contain("/nuevo <carpeta>").And.Contain("/agentes");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_message_outside_the_sessions_points_someone_who_is_not_owner_to_the_help() {
        _role = ChatRoles.Reader;

        var reply = await CreateSut().HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("solo respondo comandos").And.Contain("/ayuda").And.NotContain("/nuevo");
    }

    [Fact]
    public async Task A_message_outside_the_sessions_says_when_herdr_is_off() {
        var reply = await CreateSut(herdrEnabled: false).HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("Herdr:Enabled").And.NotContain("/nuevo");
    }

    [Fact]
    public async Task Every_private_message_outside_the_sessions_gets_the_hint() {
        var sut = CreateSut();

        await sut.HandleInboundAsync(Private("hola"));
        await sut.HandleInboundAsync(Private("¿sigues ahí?"));

        _replies.Should().HaveCount(2);
    }

    [Fact]
    public async Task The_general_topic_gets_the_hint_once_and_not_on_every_message() {
        var sut = CreateSut();

        var first = await sut.HandleInboundAsync(General("hola"));
        var second = await sut.HandleInboundAsync(General("¿qué tal?"));

        first.Should().NotBeNull();
        second.Should().BeNull();
        _replies.Should().ContainSingle();
    }

    [Fact]
    public async Task Text_in_an_open_session_topic_goes_to_the_session_by_its_terminal() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var session = Session("w3:pF", "term_a");
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", "corre los tests", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", session, false, 0));

        await CreateSut().HandleInboundAsync(Message("corre los tests"));

        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", "corre los tests", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task Text_awaited_by_an_agent_question_answers_it_instead_of_reaching_the_agent() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        _coordinator.Setup(x => x.AnswerWithTextAsync(ChatChannel.Telegram, _conversation, "1001", "Excel", It.IsAny<CancellationToken>()))
            .ReturnsAsync("✍️ Respondí «Excel» en Soportes.");

        await CreateSut().HandleInboundAsync(Message("Excel"));

        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
        _replies.Should().Equal("✍️ Respondí «Excel» en Soportes.");
    }

    [Fact]
    public async Task Text_awaited_by_an_agent_question_answers_it_even_when_topic_messages_do_not_reach_the_agent() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        _coordinator.Setup(x => x.AnswerWithTextAsync(ChatChannel.Telegram, _conversation, "1001", "Azul", It.IsAny<CancellationToken>()))
            .ReturnsAsync("✍️ Respondí «Azul» en Soportes.");

        await CreateSut(directTopicMessages: false).HandleInboundAsync(Message("Azul"));

        _replies.Should().Equal("✍️ Respondí «Azul» en Soportes.");
    }

    [Fact]
    public async Task Text_awaited_by_an_agent_question_answers_it_in_a_topic_without_a_session() {
        _coordinator.Setup(x => x.AnswerWithTextAsync(ChatChannel.Telegram, _conversation, "1001", "Azul", It.IsAny<CancellationToken>()))
            .ReturnsAsync("✍️ Respondí «Azul» en Soportes.");

        await CreateSut().HandleInboundAsync(Message("Azul"));

        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
        _replies.Should().Equal("✍️ Respondí «Azul» en Soportes.");
    }

    [Theory]
    [InlineData("//help", "/help")]
    [InlineData("/compact@mi_bot", "/compact")]
    [InlineData("/review el PR 12", "/review el PR 12")]
    public async Task Slash_commands_reach_the_agent_with_one_slash_and_without_the_bot_suffix(string text, string expected) {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var session = Session("w3:pF", "term_a");
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", session, false, 0));

        await CreateSut().HandleInboundAsync(Message(text));

        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", expected, It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Delivered_text_is_acknowledged_with_a_reaction_instead_of_a_message() {
        var reactions = Reactions(accepts: true);
        var session = OpenTopic("idle");
        Delivers(session, queued: false);

        var reply = await CreateSut().HandleInboundAsync(Message("corre los tests"));

        reply.Should().BeNull();
        _replies.Should().BeEmpty();
        reactions.Verify(x => x.ReactAsync(_conversation, "7", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_command_with_buttons_answers_with_a_keyboard_and_falls_back_to_text_without_one() {
        ChatButton[] row = [new("Sí, limpiar", "cc:a"), new("Cancelar", "cc:b")];
        _commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatCommandResult.WithButtons("¿Limpio?", [row]));

        await CreateSut().HandleInboundAsync(Message("/limpiar"));
        var keyboard = new Mock<IChatKeyboardPrompt>();
        keyboard.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _keyboards.Add(keyboard.Object);
        await CreateSut().HandleInboundAsync(Message("/limpiar"));

        _replies.Should().Equal("¿Limpio?");
        keyboard.Verify(x => x.SendKeyboardAsync(_conversation, "¿Limpio?", It.Is<IReadOnlyList<IReadOnlyList<ChatButton>>>(r => r.Single().Count == 2), "7", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_keyboard_that_times_out_falls_back_to_text_so_the_command_is_not_retried() {
        _commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatCommandResult.WithButtons("✅ Sesión creada", [[new ChatButton("Abrir", "u:1")]]));
        var keyboard = new Mock<IChatKeyboardPrompt>();
        keyboard.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        keyboard.Setup(x => x.SendKeyboardAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<IReadOnlyList<ChatButton>>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("timeout"));
        _keyboards.Add(keyboard.Object);

        var act = () => CreateSut().HandleInboundAsync(Message("/nuevo repo"));

        await act.Should().NotThrowAsync();
        _replies.Should().Equal("✅ Sesión creada");
    }

    [Fact]
    public async Task Queued_text_is_acknowledged_with_its_own_reaction() {
        var reactions = Reactions(accepts: true);
        Delivers(OpenTopic("working"), queued: true);

        await CreateSut().HandleInboundAsync(Message("y después esto"));

        _replies.Should().BeEmpty();
        reactions.Verify(x => x.ReactAsync(_conversation, "7", ChatReactionEmojis.Queued, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task When_the_reaction_fails_a_short_reply_says_why_it_waits() {
        Reactions(accepts: false);
        Delivers(OpenTopic("blocked"), queued: true);

        await CreateSut().HandleInboundAsync(Message("sigue"));

        _replies.Should().ContainSingle().Which.Should().Contain("esperando un permiso").And.Contain("/si");
    }

    [Fact]
    public async Task The_final_reply_is_tied_to_the_message_that_asked() {
        Delivers(OpenTopic("idle"), queued: false);

        await CreateSut().HandleInboundAsync(Message("corre los tests"));

        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", It.IsAny<string>(), It.Is<HerdrRequester>(r => r.MessageId == "7" && r.UserId == "1001"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_reply_to_another_message_brings_it_as_a_quote() {
        Delivers(OpenTopic("idle"), queued: false);

        await CreateSut().HandleInboundAsync(Message("hazlo con la segunda", quoted: "Hay dos opciones:\n1. A\n2. B"));

        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", "En respuesta a:\n> Hay dos opciones:\n> 1. A\n> 2. B\n\nhazlo con la segunda", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Text_in_a_topic_without_a_session_is_answered_once() {
        var keyboard = new Mock<IChatKeyboardPrompt>();
        keyboard.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _keyboards.Add(keyboard.Object);
        var sut = CreateSut();

        var first = await sut.HandleInboundAsync(Message("hola"));
        var second = await sut.HandleInboundAsync(Message("¿me lees?"));

        first!.Text.Should().Contain("no tiene una sesión de herdr");
        second.Should().BeNull();
        keyboard.Verify(x => x.SendKeyboardAsync(_conversation, It.IsAny<string>(), It.IsAny<IReadOnlyList<IReadOnlyList<ChatButton>>>(), "7", It.IsAny<CancellationToken>()), Times.Once);
    }

    private HerdrSession OpenTopic(string status) {
        _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a")).Wait();
        var session = Session("w3:pF", "term_a") is var s ? s with { Agent = s.Agent with { Status = status } } : null!;
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    private void Delivers(HerdrSession session, bool queued) {
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", session, queued, queued ? 1 : 0));
    }

    private Mock<IChatReactions> Reactions(bool accepts) {
        var reactions = new Mock<IChatReactions>();
        reactions.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        reactions.Setup(x => x.ReactAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(accepts);
        _reactions.Add(reactions.Object);
        return reactions;
    }

    [Theory]
    [InlineData(SessionTopicState.Closed)]
    [InlineData(SessionTopicState.DeletedByUser)]
    [InlineData(SessionTopicState.Silenced)]
    public async Task Text_in_a_topic_that_is_not_open_is_not_delivered_to_any_session(SessionTopicState state) {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", state, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pD", "term_z"));

        await CreateSut().HandleInboundAsync(Message("borra todo"));

        _coordinator.Verify(x => x.AnswerWithTextAsync(ChatChannel.Telegram, _conversation, "1001", "borra todo", It.IsAny<CancellationToken>()), Times.Once);
        _coordinator.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("está cerrada");
    }

    [Fact]
    public async Task Text_in_the_topic_of_a_terminal_that_is_gone_is_not_delivered_to_whoever_reuses_its_pane() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("w3:pD", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pD", "term_z"));

        await CreateSut().HandleInboundAsync(Message("borra todo"));

        _coordinator.Verify(x => x.AnswerWithTextAsync(ChatChannel.Telegram, _conversation, "1001", "borra todo", It.IsAny<CancellationToken>()), Times.Once);
        _coordinator.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("No encuentro abierta");
    }

    [Fact]
    public async Task File_in_an_open_session_topic_goes_to_the_session_inbox_by_its_terminal() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        var message = WithAttachment(null);
        _attachments.Setup(x => x.AcceptAsync(message, "term_a", It.IsAny<CancellationToken>())).ReturnsAsync("📤 Enviado.");

        await CreateSut().HandleInboundAsync(message);

        _attachments.Verify(x => x.AcceptAsync(message, "term_a", It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task Text_after_an_album_reaches_the_agent_after_the_album() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var session = Session("w3:pF", "term_a");
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var order = new List<string>();
        _attachments.Setup(x => x.FlushPendingAsync(ChatChannel.Telegram, _conversation, It.IsAny<CancellationToken>()))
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
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        _sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(Session("w3:pF", "term_a"));
        _attachments.Setup(x => x.AcceptAsync(It.IsAny<InboundChatMessage>(), "term_a", It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);

        var outbound = await CreateSut().HandleInboundAsync(WithAttachment("revisa"));

        outbound.Should().BeNull();
        _replies.Should().BeEmpty();
    }

    [Fact]
    public async Task File_in_a_closed_topic_is_not_saved_for_any_session() {
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Soportes", SessionTopicState.Closed, TerminalId: "term_a"));

        await CreateSut().HandleInboundAsync(WithAttachment("revisa"));

        _attachments.VerifyNoOtherCalls();
        _replies.Should().ContainSingle().Which.Should().Contain("está cerrada");
    }

    private static InboundChatMessage WithAttachment(string? caption) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = _conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = "1001" },
            Text = caption,
            IsBotMentioned = true,
            IsGroupConversation = true,
            Attachments = [new ChatAttachment { ExternalMediaId = "p1", MimeType = "image/jpeg" }]
        };
    }

    private ChatInboundAppService CreateSut(bool directTopicMessages = true, bool herdrEnabled = true) {
        var access = new Mock<IChatAccessAppService>();
        access.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatAccessDecision.Allow(_role, Guid.NewGuid()));
        var user = new Mock<ICurrentChatUser>();
        user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns((string role) => ChatRoles.IsAtLeast(_role, role));
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
        var resolver = new ConversationScopeResolver(_map, _sessions.Object, new StaticOptions<TelegramForumOptions>(forum), NullLogger<ConversationScopeResolver>.Instance);

        return new ChatInboundAppService(
            access.Object,
            _commands.Object,
            _coordinator.Object,
            resolver,
            Microsoft.Extensions.Options.Options.Create(new HerdrSessionsOptions { Enabled = herdrEnabled, DirectTopicMessages = directTopicMessages }),
            user.Object,
            [_outbound.Object],
            _reactions,
            _keyboards,
            _attachments.Object,
            _unbound.Create(),
            _unbound.Memory,
            _unbound.Time,
            NullLogger<ChatInboundAppService>.Instance);
    }

    private static InboundChatMessage Private(string text) {
        return new InboundChatMessage { MessageId = "8", Channel = ChatChannel.Telegram, ConversationId = "1001", Sender = new ChatUser { Id = "1001" }, Text = text, IsBotMentioned = true };
    }

    private static InboundChatMessage General(string text) {
        return new InboundChatMessage { MessageId = "8", Channel = ChatChannel.Telegram, ConversationId = _forumChatId, Sender = new ChatUser { Id = "1001" }, Text = text, IsBotMentioned = true, IsGroupConversation = true };
    }

    private static InboundChatMessage Message(string text, string? quoted = null) {
        return new InboundChatMessage {
            QuotedText = quoted,
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = _conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = "1001" },
            Text = text,
            IsBotMentioned = true,
            IsGroupConversation = true
        };
    }

    private static HerdrSession Session(string paneId, string terminalId) {
        return new HerdrSession(4, new HerdrAgent(paneId, "w3", "w3:t1", "claude", "idle", "Claude Code", @"C:\src", false, TerminalId: terminalId), "Soportes", true);
    }
}
