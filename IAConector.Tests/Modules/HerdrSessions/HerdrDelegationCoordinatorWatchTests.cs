using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Domain.Tools;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Permisos de sesiones que nadie delegó: se muestran con botones en su tema y los responde quien pueda escribirle.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private const string _topic = "-100200:77";
    private const string _operator = "2002";

    private readonly Mock<IChatAccessAppService> _accessMock = CreateAccessMock();

    private static Mock<IChatAccessAppService> CreateAccessMock() {
        var mock = new Mock<IChatAccessAppService>();
        mock.Setup(x => x.AuthorizeAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((InboundChatMessage probe, CancellationToken _) => probe.Sender.Id switch {
                _owner => ChatAccessDecision.Allow(ChatRoles.Owner, null),
                _operator => ChatAccessDecision.Allow(ChatRoles.Operator, null),
                _ => ChatAccessDecision.Deny(ChatAccessOutcome.Unknown, "desconocido")
            });
        return mock;
    }

    private HerdrSession BlockedPrueba() {
        SetPrueba("blocked", 11);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_proceedScreen);
        return new HerdrSession(2, _pruebaAgent, "prueba", Writable: true);
    }

    [Fact]
    public async Task A_blocked_session_nobody_delegated_gets_its_dialog_with_versioned_buttons_in_its_topic() {
        var session = BlockedPrueba();
        string? conversation = null;
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<ChatButton>, CancellationToken>((to, text, buttons, _) => {
                conversation = to;
                _sentButtons.Add((text, buttons));
            })
            .Returns(Task.CompletedTask);

        var shown = await CreateSut().PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        shown.Should().BeTrue();
        conversation.Should().Be(_topic);
        var (text, buttons) = _sentButtons.Should().ContainSingle().Subject;
        text.Should().StartWith("⏸️ prueba (#2) está esperando tu respuesta").And.Contain("Do you want to proceed?");
        buttons.Select(b => b.Text).Should().Equal("1. Yes", "2. No", "Esc (cancelar)");
        buttons.Should().OnlyContain(b => b.CallbackData.StartsWith("hd:") && b.CallbackData.Contains(".1:"));
    }

    [Fact]
    public async Task The_same_blocked_dialog_is_not_posted_twice() {
        var session = BlockedPrueba();
        var sut = CreateSut();

        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        var again = await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        await sut.TickAsync();

        again.Should().BeFalse();
        _sentButtons.Should().ContainSingle();
        sut.ListActive().Should().ContainSingle().Which.Instruction.Should().Be("(permiso pedido en la terminal)");
    }

    [Fact]
    public async Task A_session_whose_delegation_already_shows_the_dialog_is_left_to_it() {
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "borra hola.txt", _requester);
        var session = BlockedPrueba();
        await sut.TickAsync();

        var shown = await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        shown.Should().BeFalse();
        _sentButtons.Should().ContainSingle();
    }

    [Fact]
    public async Task A_question_of_a_delegation_asked_elsewhere_is_copied_once_to_the_session_topic() {
        _screen = AgentAskScreens.SingleQuestion;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(() => _screen);
        var conversations = new List<string>();
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<ChatButton>, CancellationToken>((to, text, buttons, _) => {
                conversations.Add(to);
                _sentButtons.Add((text, buttons));
            })
            .Returns(Task.CompletedTask);
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "prepara el informe", _requester);
        SetPrueba("blocked", 11);
        await sut.TickAsync();
        var session = new HerdrSession(2, _pruebaAgent, "prueba", Writable: true);

        var shown = await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        var again = await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        shown.Should().BeTrue();
        again.Should().BeFalse();
        conversations.Should().Equal(_requester.ConversationId, _topic);
        _sentButtons[1].Buttons.Select(b => b.CallbackData).Should().Equal(_sentButtons[0].Buttons.Select(b => b.CallbackData));
    }

    [Fact]
    public async Task The_active_list_tells_a_watch_from_an_instruction_still_in_the_queue() {
        var sut = CreateSut();
        await sut.PresentBlockedAsync(BlockedPrueba(), ChatChannel.Telegram, _topic);
        await sut.DelegateDirectAsync("2", "corre los tests", _requester);

        sut.ListActive().Select(d => (d.Following, d.IsWatch)).Should().Equal((true, true), (false, false));
    }

    [Fact]
    public async Task A_read_only_session_gets_no_buttons() {
        var session = BlockedPrueba() with { Writable = false };

        var shown = await CreateSut().PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        shown.Should().BeFalse();
        _sentButtons.Should().BeEmpty();
    }

    [Fact]
    public async Task Anyone_who_can_write_to_the_session_answers_and_the_key_goes_to_its_terminal() {
        var session = BlockedPrueba();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        var no = _sentButtons.Single().Buttons[1].CallbackData;

        var outcome = await sut.HandleButtonAsync(no, _owner);

        outcome.Ack.Should().Be("Enviado.");
        outcome.ReplacementText.Should().Contain("«2. No»");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "2"), It.IsAny<CancellationToken>()), Times.Once);
        _accessMock.Verify(x => x.AuthorizeAsync(It.Is<InboundChatMessage>(m => m.ConversationId == _topic && m.ThreadId == 77 && m.Sender.Id == _owner), It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData(_operator)]
    [InlineData("3003")]
    public async Task Someone_who_cannot_write_to_the_session_cannot_answer(string userId) {
        var session = BlockedPrueba();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        var outcome = await sut.HandleButtonAsync(_sentButtons.Single().Buttons[0].CallbackData, userId);

        outcome.Ack.Should().Contain("Solo quien puede escribirle");
        outcome.ReplacementText.Should().BeNull();
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_changed_dialog_is_shown_again_instead_of_pressing_the_old_key() {
        var session = BlockedPrueba();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_overwriteScreen);

        var outcome = await sut.HandleButtonAsync(_sentButtons[0].Buttons[0].CallbackData, _owner);

        outcome.Ack.Should().Contain("cambió");
        _sentButtons.Should().HaveCount(2);
        _sentButtons[1].Buttons.Should().OnlyContain(b => b.CallbackData.Contains(".2:"));
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task When_the_session_moves_on_the_watch_ends_without_a_finished_notice() {
        var session = BlockedPrueba();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        await sut.HandleButtonAsync(_sentButtons.Single().Buttons[0].CallbackData, _owner);

        SetPrueba("working", 12);
        await sut.TickAsync();
        SetPrueba("idle", 13);
        await sut.TickAsync();

        sut.ListActive().Should().BeEmpty();
        _sentTexts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_watch_whose_session_closed_is_dropped_silently() {
        var session = BlockedPrueba();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent]);

        await sut.TickAsync();

        sut.ListActive().Should().BeEmpty();
        _sentTexts.Should().BeEmpty();
    }

    [Fact]
    public async Task Text_written_in_the_topic_while_blocked_is_queued_and_shows_the_dialog_with_buttons() {
        var sut = CreateSut();
        BlockedPrueba();
        var requester = _requester with { ConversationId = _topic };

        var ticket = await sut.DelegateDirectAsync("2", "y después corre los tests", requester);

        ticket.Queued.Should().BeTrue();
        _sentButtons.Should().ContainSingle().Which.Text.Should().Contain("Do you want to proceed?");
        await sut.HandleButtonAsync(_sentButtons[0].Buttons[0].CallbackData, _owner);
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);

        SetPrueba("idle", 13);
        await sut.TickAsync();
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "y después corre los tests", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Text_written_again_while_blocked_reshows_the_dialog_and_expires_the_old_buttons() {
        var sut = CreateSut();
        var session = BlockedPrueba();
        await sut.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        await sut.DelegateDirectAsync("2", "¿sigues?", _requester with { ConversationId = _topic });

        _sentButtons.Should().HaveCount(2);
        var stale = await sut.HandleButtonAsync(_sentButtons[0].Buttons[0].CallbackData, _owner);
        stale.Ack.Should().Be("Ese botón venció.");
    }

    private List<string> CaptureButtonConversations() {
        var conversations = new List<string>();
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<ChatButton>, CancellationToken>((to, text, buttons, _) => {
                conversations.Add(to);
                _sentButtons.Add((text, buttons));
            })
            .Returns(Task.CompletedTask);
        return conversations;
    }

    [Fact]
    public async Task Text_in_the_topic_while_a_delegation_from_another_chat_waits_copies_its_dialog_with_the_same_buttons() {
        var conversations = CaptureButtonConversations();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "borra hola.txt", _requester);
        BlockedPrueba();
        await sut.TickAsync();

        await sut.DelegateDirectAsync("2", "¿sigues?", _requester with { ConversationId = _topic });

        conversations.Should().Equal(_requester.ConversationId, _topic);
        _sentButtons[1].Buttons.Select(b => b.CallbackData).Should().Equal(_sentButtons[0].Buttons.Select(b => b.CallbackData));
        (await sut.HandleButtonAsync(_sentButtons[1].Buttons[0].CallbackData, _owner)).Ack.Should().Be("Enviado.");
    }

    [Fact]
    public async Task Only_whoever_asked_the_other_chat_delegation_answers_its_dialog_from_the_topic() {
        CaptureButtonConversations();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "borra hola.txt", _requester);
        BlockedPrueba();
        await sut.TickAsync();
        await sut.DelegateDirectAsync("2", "¿sigues?", _requester with { ConversationId = _topic, UserId = _operator });

        var outcome = await sut.HandleButtonAsync(_sentButtons[1].Buttons[0].CallbackData, _operator);

        outcome.Ack.Should().Be("Solo quien pidió la tarea puede responder.");
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_changed_dialog_of_an_other_chat_delegation_is_presented_again_to_both_chats() {
        var conversations = CaptureButtonConversations();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "borra hola.txt", _requester);
        BlockedPrueba();
        await sut.TickAsync();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_overwriteScreen);

        await sut.DelegateDirectAsync("2", "¿sigues?", _requester with { ConversationId = _topic });

        conversations.Should().Equal(_requester.ConversationId, _requester.ConversationId, _topic);
        _sentButtons[2].Buttons.Should().OnlyContain(b => b.CallbackData.Contains(".2:"));
    }

    [Fact]
    public async Task A_dialog_shown_before_a_restart_keeps_working_and_is_not_posted_again() {
        var session = BlockedPrueba();
        await CreateSut().PresentBlockedAsync(session, ChatChannel.Telegram, _topic);

        var restarted = CreateSut();
        var again = await restarted.PresentBlockedAsync(session, ChatChannel.Telegram, _topic);
        var outcome = await restarted.HandleButtonAsync(_sentButtons.Single().Buttons[0].CallbackData, _owner);

        again.Should().BeFalse();
        outcome.Ack.Should().Be("Enviado.");
    }
}
