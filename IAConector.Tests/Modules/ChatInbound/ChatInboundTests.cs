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
    private const string _controllerTerminal = "term_h";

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
    private readonly HerdrControllerIdentity _controller = new();
    private readonly Mock<IHerdrControllerKeeper> _keeper = new();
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

    [Fact]
    public async Task Owner_text_in_the_private_chat_goes_to_the_controller_and_its_answer_is_tied_to_that_chat() {
        ControllerOpen();
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("¿qué sesiones siguen ocupadas?"));

        _coordinator.Verify(x => x.DelegateDirectAsync(
            _controllerTerminal,
            "¿qué sesiones siguen ocupadas?",
            It.Is<HerdrRequester>(r => r.Channel == ChatChannel.Telegram && r.ConversationId == "1001" && r.UserId == "1001" && r.MessageId == "8"),
            It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task Private_text_to_the_controller_is_acknowledged_with_a_reaction() {
        var reactions = Reactions(accepts: true);
        ControllerOpen();
        DeliversToController(queued: false);

        var reply = await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        reply.Should().BeNull();
        _replies.Should().BeEmpty();
        reactions.Verify(x => x.ReactAsync("1001", "8", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Private_text_to_a_controller_waiting_for_a_permission_says_it_waits() {
        Reactions(accepts: false);
        ControllerOpen("blocked");
        DeliversToController(queued: true, status: "blocked");

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("y luego esto"));

        _replies.Should().ContainSingle().Which.Should().Contain("Hermes").And.Contain("esperando un permiso").And.Contain("/si");
    }

    [Fact]
    public async Task Private_text_that_the_controller_cannot_take_gets_the_reason_instead_of_being_lost() {
        ControllerOpen();
        _coordinator.Setup(x => x.DelegateDirectAsync(_controllerTerminal, It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("No existe la sesión 'term_h'."));

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        _replies.Should().Equal("⚠️ No existe la sesión 'term_h'.");
    }

    [Fact]
    public async Task A_file_in_the_private_chat_goes_to_the_controller_inbox() {
        ControllerOpen();
        var message = PrivateWith(new ChatAttachment { ExternalMediaId = "p1", MimeType = "image/jpeg" }, "mira este error");
        _attachments.Setup(x => x.AcceptAsync(message, _controllerTerminal, It.IsAny<CancellationToken>())).ReturnsAsync("📤 Enviado.");

        await CreateSut(controller: Hermes()).HandleInboundAsync(message);

        _attachments.Verify(x => x.AcceptAsync(message, _controllerTerminal, It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task A_voice_note_in_the_private_chat_goes_to_the_controller_and_its_echo_comes_back_there() {
        ControllerOpen();
        var message = PrivateWith(new ChatAttachment { ExternalMediaId = "v1", MimeType = "audio/ogg", FileName = "voice.ogg", IsVoiceNote = true });
        _attachments.Setup(x => x.AcceptAsync(message, _controllerTerminal, It.IsAny<CancellationToken>())).ReturnsAsync("🎙️ Entendí: revisa el build");

        await CreateSut(controller: Hermes()).HandleInboundAsync(message);

        _outbound.Verify(x => x.SendTextAsync(It.Is<OutboundChatMessage>(m => m.ConversationId == "1001" && m.ReplyToMessageId == "8" && m.Text == "🎙️ Entendí: revisa el build"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Commands_in_the_private_chat_keep_answering_as_commands() {
        ControllerOpen();
        _commands.Setup(x => x.TryExecuteAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(ChatCommandResult.Text("2 sesiones"));

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("/agentes"));

        _replies.Should().Equal("2 sesiones");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_slash_command_the_bot_does_not_have_reaches_the_controller_like_in_its_topic() {
        ControllerOpen();
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("/compact@mi_bot"));

        _coordinator.Verify(x => x.DelegateDirectAsync(_controllerTerminal, "/compact", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Someone_who_is_not_owner_gets_the_same_hint_in_private_with_the_controller_on() {
        _role = ChatRoles.Operator;
        ControllerOpen();

        var reply = await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("solo respondo comandos").And.NotContain("Hermes");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_general_topic_and_other_groups_keep_the_hint_with_the_controller_on() {
        ControllerOpen();
        var sut = CreateSut(controller: Hermes());

        var general = await sut.HandleInboundAsync(General("hola"));
        var group = await sut.HandleInboundAsync(new InboundChatMessage { MessageId = "9", Channel = ChatChannel.Telegram, ConversationId = "-100555", Sender = new ChatUser { Id = "1001" }, Text = "@bot hola", IsBotMentioned = true, IsGroupConversation = true });

        general!.Text.Should().Contain("no hay una sesión de Claude Code");
        group!.Text.Should().Contain("no hay una sesión de Claude Code");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
        _attachments.Verify(x => x.AcceptAsync(It.IsAny<InboundChatMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task With_the_controller_off_or_kept_out_of_the_private_chat_the_hint_stays(bool enabled, bool answerPrivateChat) {
        ControllerOpen();

        var reply = await CreateSut(controller: new HerdrControllerOptions { Enabled = enabled, Name = "Hermes", AnswerPrivateChat = answerPrivateChat }).HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("no hay una sesión de Claude Code").And.Contain("/nuevo <carpeta>");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task With_herdr_off_the_private_chat_keeps_the_herdr_hint() {
        ControllerOpen();

        var reply = await CreateSut(herdrEnabled: false, controller: Hermes()).HandleInboundAsync(Private("hola"));

        reply!.Text.Should().Contain("Herdr:Enabled");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_controller_that_is_not_configured_right_says_it_is_not_available_by_its_name() {
        ControllerOpen();
        _controller.Active = false;

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        _replies.Should().ContainSingle().Which.Should().Contain("«Hermes» no está disponible").And.Contain("no le entregué tu mensaje");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_controller_that_is_not_open_is_opened_for_the_private_message_and_then_gets_it() {
        ControllerOpen();
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Session("w3:pF", "term_a")]);
        _keeper.Setup(x => x.OpenNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HerdrControllerOpening(HermesSession("idle"), null));
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("¿qué quedó pendiente?"));

        _replies.Should().Equal("⏳ Abriendo Hermes…", "📤 Enviado.");
        _coordinator.Verify(x => x.DelegateDirectAsync(_controllerTerminal, "¿qué quedó pendiente?", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_file_for_a_controller_that_is_not_open_reaches_it_once_it_is_open() {
        ControllerOpen();
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _keeper.Setup(x => x.OpenNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HerdrControllerOpening(HermesSession("idle"), null));
        var message = PrivateWith(new ChatAttachment { ExternalMediaId = "p1", MimeType = "image/jpeg" });
        _attachments.Setup(x => x.AcceptAsync(message, _controllerTerminal, It.IsAny<CancellationToken>())).ReturnsAsync("📤 Enviado.");

        await CreateSut(controller: Hermes()).HandleInboundAsync(message);

        _attachments.Verify(x => x.AcceptAsync(message, _controllerTerminal, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task When_the_controller_cannot_be_opened_the_message_is_not_delivered_and_it_says_why() {
        ControllerOpen();
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _keeper.Setup(x => x.OpenNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(HerdrControllerOpening.Failed("Claude Code no arrancó en la pestaña que abrí (timeout)."));

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        _replies.Should().HaveCount(2);
        _replies[0].Should().Be("⏳ Abriendo Hermes…");
        _replies[1].Should().Contain("No pude abrir «Hermes»").And.Contain("(Claude Code no arrancó en la pestaña que abrí (timeout))").And.Contain("no le llegó");
        _coordinator.Verify(x => x.DelegateDirectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Text_in_the_closed_topic_of_the_controller_opens_it_and_gets_delivered() {
        _controller.Active = true;
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w6:p3", 45, "Asistente · Hermes", SessionTopicState.Closed, TerminalId: "term_viejo"));
        _keeper.Setup(x => x.OpenNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HerdrControllerOpening(HermesSession("idle"), null));
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Message("sigue con lo de ayer"));

        _replies.Should().Equal("⏳ Abriendo Hermes…", "📤 Enviado.");
        _coordinator.Verify(x => x.DelegateDirectAsync(_controllerTerminal, "sigue con lo de ayer", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Text_in_an_old_topic_of_the_controller_while_it_is_open_reaches_it_without_the_opening_notice() {
        _controller.Active = true;
        _controller.TerminalId = _controllerTerminal;
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w6:p3", 45, "Asistente · Hermes", SessionTopicState.Closed, TerminalId: "term_viejo"));
        _keeper.Setup(x => x.OpenNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HerdrControllerOpening(HermesSession("idle"), null));
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Message("hola"));

        _replies.Should().Equal("📤 Enviado.");
    }

    [Fact]
    public async Task Text_in_the_closed_topic_of_another_session_does_not_open_the_controller() {
        _controller.Active = true;
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 45, "Trabajo · Soportes", SessionTopicState.Closed, TerminalId: "term_a"));

        await CreateSut(controller: Hermes()).HandleInboundAsync(Message("hola"));

        _replies.Should().ContainSingle().Which.Should().Contain("«Trabajo · Soportes» está cerrada");
        _keeper.Verify(x => x.OpenNowAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Herdr_not_answering_says_the_controller_is_not_available() {
        ControllerOpen();
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no responde"));

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        _replies.Should().ContainSingle().Which.Should().Contain("«Hermes» no está disponible");
    }

    [Fact]
    public async Task Two_tabs_with_the_controller_name_send_to_the_terminal_the_bot_keeps_open() {
        var kept = ControllerOpen();
        var other = kept with { Number = 2, Agent = kept.Agent with { PaneId = "w2:pH", TerminalId = "term_otra" } };
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([other, kept]);
        DeliversToController(queued: false);

        await CreateSut(controller: Hermes()).HandleInboundAsync(Private("hola"));

        _coordinator.Verify(x => x.DelegateDirectAsync(_controllerTerminal, "hola", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private HerdrSession ControllerOpen(string status = "idle") {
        _controller.Active = true;
        _controller.TerminalId = _controllerTerminal;
        var hermes = HermesSession(status);
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Session("w3:pF", "term_a"), hermes]);
        return hermes;
    }

    private void DeliversToController(bool queued, string status = "idle") {
        _coordinator.Setup(x => x.DelegateDirectAsync(_controllerTerminal, It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", HermesSession(status), queued, queued ? 1 : 0));
    }

    private static HerdrSession HermesSession(string status) {
        return new HerdrSession(1, new HerdrAgent("w1:pH", "w1", "w1:tH", "claude", status, "Claude Code", @"C:\src", false, TerminalId: _controllerTerminal), "Hermes", true);
    }

    private static HerdrControllerOptions Hermes(bool answerPrivateChat = true) {
        return new HerdrControllerOptions { Enabled = true, Name = "Hermes", AnswerPrivateChat = answerPrivateChat };
    }

    private static InboundChatMessage PrivateWith(ChatAttachment attachment, string? caption = null) {
        return new InboundChatMessage { MessageId = "8", Channel = ChatChannel.Telegram, ConversationId = "1001", Sender = new ChatUser { Id = "1001" }, Text = caption, IsBotMentioned = true, Attachments = [attachment] };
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

    private ChatInboundAppService CreateSut(bool directTopicMessages = true, bool herdrEnabled = true, HerdrControllerOptions? controller = null) {
        var access = new Mock<IChatAccessAppService>();
        access.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChatAccessDecision.Allow(_role, Guid.NewGuid()));
        var user = new Mock<ICurrentChatUser>();
        user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns((string role) => ChatRoles.IsAtLeast(_role, role));
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
        var resolver = new ConversationScopeResolver(_map, _sessions.Object, new StaticOptions<TelegramForumOptions>(forum), NullLogger<ConversationScopeResolver>.Instance);
        var herdrOptions = Microsoft.Extensions.Options.Options.Create(new HerdrSessionsOptions { Enabled = herdrEnabled, DirectTopicMessages = directTopicMessages, Controller = controller ?? new HerdrControllerOptions() });
        var controllerSessions = new HerdrControllerSessionManager(_sessions.Object, _controller, _keeper.Object, herdrOptions, NullLogger<HerdrControllerSessionManager>.Instance);

        return new ChatInboundAppService(
            access.Object,
            _commands.Object,
            _coordinator.Object,
            resolver,
            controllerSessions,
            herdrOptions,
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
