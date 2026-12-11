using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Preguntas de AskUserQuestion respondidas con botones: opciones, casillas, «Otro…» con texto, varias pestañas y la revisión.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private static readonly ChatRecipient TopicRecipient = new(ChatChannel.Telegram, Topic);

    private readonly List<string> _keys = [];
    private readonly List<string> _typed = [];

    private void OnKeys(Func<string, string, string?> next) {
        _herdrClientMock.Setup(x => x.SendKeysAsync("w1:p2", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, keys, _) => {
                foreach(var key in keys) {
                    _keys.Add(key);
                    _screen = next(key, _screen) ?? _screen;
                }
            })
            .Returns(Task.CompletedTask);
    }

    private void OnText(Func<string, string, string?> next) {
        _herdrClientMock.Setup(x => x.SendTextAsync("w1:p2", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, text, _) => {
                _typed.Add(text);
                _screen = next(text, _screen) ?? _screen;
            })
            .Returns(Task.CompletedTask);
    }

    private Mock<IChatTextRequest> AddTextRequest() {
        var outbound = new Mock<IChatOutboundClient>();
        outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        var request = outbound.As<IChatTextRequest>();
        request.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _otherOutbound.Add(outbound.Object);
        return request;
    }

    private string Button(string label) {
        return _sentButtons[^1].Buttons.Single(b => b.Text == label).CallbackData;
    }

    private static string Toggle(string key, string screen) {
        var lines = screen.Split('\n').Select(line => {
            if(!line.TrimStart('❯', ' ').StartsWith($"{key}. [", StringComparison.Ordinal)) {
                return line;
            }

            return line.Contains("[ ]", StringComparison.Ordinal) ? line.Replace("[ ]", "[✔]", StringComparison.Ordinal) : line.Replace("[✔]", "[ ]", StringComparison.Ordinal);
        });
        return string.Join('\n', lines);
    }

    [Fact]
    public async Task A_question_arrives_with_one_button_per_option_plus_other_and_esc() {
        await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);

        var (text, buttons) = _sentButtons.Should().ContainSingle().Subject;
        text.Should().StartWith("❓ prueba (#2) te pregunta:\n\n¿En qué formato quieres el informe?")
            .And.Contain("1. PDF — Listo para imprimir")
            .And.Contain("2. Markdown — Fácil de editar")
            .And.NotContain("Type something");
        buttons.Select(b => b.Text).Should().Equal("1. PDF", "2. Markdown", "✍️ Otro…", "Esc (cancelar)");
    }

    [Fact]
    public async Task Picking_an_option_presses_its_number_and_the_delegation_goes_back_to_working() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        OnKeys((key, _) => key == "2" ? "● Preparo el informe en Markdown." : null);

        var outcome = await sut.HandleButtonAsync(Button("2. Markdown"), Owner);

        outcome.Should().Be(new HerdrButtonOutcome("Enviado.", "▶️ Respondí «2. Markdown» en prueba. Te aviso cuando termine."));
        _keys.Should().Equal("2");
        sut.ListActive().Single().State.Should().Be("trabajando");
    }

    [Fact]
    public async Task A_moved_cursor_does_not_make_the_buttons_stale() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        OnKeys((key, _) => key == "1" ? "● Sigo." : null);
        _screen = AgentAskScreens.WithCursorOnOption(AgentAskScreens.FirstOfTwo, 2);

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), Owner);

        outcome.Ack.Should().Be("Enviado.");
        _keys.Should().Equal("1");
    }

    [Fact]
    public async Task With_the_cursor_in_the_text_field_the_option_number_is_pressed_after_leaving_it() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        OnKeys((key, screen) => key switch {
            "up" => AgentAskScreens.WithCursorOnOption(screen, 2),
            "1" => "● Sigo.",
            _ => null
        });
        _screen = AgentAskScreens.WithCursorOnOption(AgentAskScreens.FirstOfTwo, 3);

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), Owner);

        outcome.Ack.Should().Be("Enviado.");
        _keys.Should().Equal("up", "1");
    }

    [Fact]
    public async Task No_option_number_is_pressed_while_the_cursor_stays_in_the_text_field() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        OnKeys((_, _) => null);
        _screen = AgentAskScreens.WithCursorOnOption(AgentAskScreens.FirstOfTwo, 3);

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), Owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().Equal("up", "up");
    }

    [Fact]
    public async Task A_checkbox_is_not_toggled_by_typing_its_number_in_the_text_field() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(4));
        OnKeys((key, screen) => key == "up" ? AgentAskScreens.MultiWithCursorOn(3) : Toggle(key, screen));

        var outcome = await sut.HandleButtonAsync(Button("☐ Pera"), Owner);

        outcome.Ack.Should().Be("Marcada.");
        _keys.Should().Equal("up", "2");
    }

    [Fact]
    public async Task A_real_option_named_other_gets_its_own_button_and_other_types_in_the_text_field() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithRealOther);
        _sentButtons.Single().Buttons.Select(b => b.Text).Should().Equal("1. Rojo", "2. Verde", "3. Otro", "✍️ Otro…", "Esc (cancelar)");
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        OnKeys((key, screen) => key switch {
            "4" => AgentAskScreens.WithCursorOnOption(screen, 4),
            "enter" => "● Uso azul.",
            _ => null
        });
        OnText((text, screen) => screen.Replace("4. Type something.", $"4. {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Azul");

        reply.Should().Be("✍️ Respondí «Azul» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("4", "enter");
        _typed.Should().Equal("Azul");
    }

    [Fact]
    public async Task The_real_option_named_other_is_answered_with_its_number() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithRealOther);
        OnKeys((key, _) => key == "3" ? "● Dime cuál." : null);

        var outcome = await sut.HandleButtonAsync(Button("3. Otro"), Owner);

        outcome.ReplacementText.Should().Be("▶️ Respondí «3. Otro» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("3");
    }

    [Fact]
    public async Task Other_does_not_press_its_number_when_the_cursor_is_already_in_the_text_field() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithCursorOnOption(AgentAskScreens.SingleQuestion, 3));
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        OnKeys((key, _) => key == "enter" ? "● Lo armo en Excel." : null);
        OnText((text, screen) => screen.Replace("3. Type something.", $"3. {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Excel");

        reply.Should().Be("✍️ Respondí «Excel» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("enter");
        _typed.Should().Equal("Excel");
    }

    [Fact]
    public async Task The_next_question_is_sent_right_after_answering_one_and_old_buttons_expire() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        var first = _sentButtons[0];
        first.Text.Should().Contain("te pregunta (1 de 2)");
        OnKeys((key, _) => key == "2" ? AgentAskScreens.SecondOfTwoMulti : null);

        var outcome = await sut.HandleButtonAsync(Button("2. Verde"), Owner);

        outcome.ReplacementText.Should().Be("▶️ Respondí «2. Verde» en prueba. Te mandé la siguiente.");
        _sentButtons.Should().HaveCount(2);
        var (text, buttons) = _sentButtons[1];
        text.Should().Contain("te pregunta (2 de 2)").And.Contain("¿Qué frutas?").And.Contain("1. Manzana — Fruta manzana").And.EndWith("Marca una o varias y toca «Enviar».");
        buttons.Select(b => b.Text).Should().Equal("☑ Manzana", "☐ Pera", "☑ Uva", "☐ ✍️ Otro…", "✅ Enviar", "Esc (cancelar)");
        buttons.Should().OnlyContain(b => b.CallbackData.Contains(".2:"));
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");

        var stale = await sut.HandleButtonAsync(first.Buttons[0].CallbackData, Owner);

        stale.Ack.Should().Be("Ese botón venció.");
        _keys.Should().Equal("2");
    }

    [Fact]
    public async Task A_checkbox_is_toggled_in_the_terminal_and_the_same_message_shows_the_new_marks() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SecondOfTwoMulti);
        var original = _sentButtons.Single().Buttons;
        OnKeys(Toggle);
        var pera = Button("☐ Pera");

        var marked = await sut.HandleButtonAsync(pera, Owner);
        var unmarked = await sut.HandleButtonAsync(pera, Owner);

        marked.Ack.Should().Be("Marcada.");
        marked.ReplacementText.Should().Contain("¿Qué frutas?");
        marked.ReplacementButtons!.Select(b => b.Text).Should().Equal("☑ Manzana", "☑ Pera", "☑ Uva", "☐ ✍️ Otro…", "✅ Enviar", "Esc (cancelar)");
        marked.ReplacementButtons!.Select(b => b.CallbackData).Should().Equal(original.Select(b => b.CallbackData));
        unmarked.Ack.Should().Be("Desmarcada.");
        unmarked.ReplacementButtons![1].Text.Should().Be("☐ Pera");
        _keys.Should().Equal("2", "2");
        _sentButtons.Should().ContainSingle();
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");
    }

    [Fact]
    public async Task Send_moves_the_cursor_to_submit_rereading_the_screen_and_then_shows_the_review() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(1));
        var cursor = 1;
        OnKeys((key, _) => key switch {
            "down" => AgentAskScreens.MultiWithCursorOn(cursor = cursor == 4 ? 0 : cursor + 1),
            "enter" when cursor == 0 => AgentAskScreens.Review,
            _ => null
        });

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), Owner);

        _keys.Should().Equal("down", "down", "down", "down", "enter");
        outcome.ReplacementText.Should().Be("▶️ Envié lo que marcaste en prueba. Te mandé la siguiente.");
        var (text, buttons) = _sentButtons[^1];
        text.Should().StartWith("📋 prueba (#2): revisa tus respuestas antes de enviarlas.").And.Contain("● ¿Qué frutas?\n→ Manzana, Uva");
        buttons.Select(b => b.Text).Should().Equal("✅ Enviar respuestas", "✖ Cancelar");
    }

    [Fact]
    public async Task Send_does_not_press_enter_when_the_cursor_never_reaches_submit() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(1));
        OnKeys((_, _) => null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), Owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().HaveCount(12).And.OnlyContain(k => k == "down");
    }

    [Fact]
    public async Task Send_stops_when_the_question_changes_while_moving_the_cursor() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(1));
        OnKeys((key, _) => key == "down" ? "● El agente siguió solo." : null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), Owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().Equal("down");
    }

    [Fact]
    public async Task The_review_is_submitted_with_its_submit_option() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.Review);
        OnKeys((key, _) => key == "enter" ? "● Gracias: sigo con Verde y Manzana, Uva." : null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar respuestas"), Owner);

        _keys.Should().Equal("enter");
        outcome.ReplacementText.Should().Be("▶️ Envié tus respuestas a prueba. Te aviso cuando termine.");
        sut.ListActive().Single().State.Should().Be("trabajando");
    }

    [Fact]
    public async Task Esc_cancels_the_question() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        OnKeys((_, _) => "● Entendido, no hago el informe.");

        var outcome = await sut.HandleButtonAsync(Button("Esc (cancelar)"), Owner);

        _keys.Should().Equal("esc");
        outcome.ReplacementText.Should().Be("▶️ Cancelé la pregunta en prueba.");
    }

    [Fact]
    public async Task A_button_of_a_question_that_changed_presses_nothing_and_sends_the_current_one() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        var verde = Button("2. Verde");
        _screen = AgentAskScreens.SecondOfTwoMulti;

        var outcome = await sut.HandleButtonAsync(verde, Owner);

        outcome.Ack.Should().Be("La pregunta cambió: te mandé la nueva.");
        VerifyNoKeysSent();
        _sentButtons[^1].Text.Should().Contain("¿Qué frutas?");
    }

    [Fact]
    public async Task Other_asks_for_the_text_where_it_was_pressed_and_types_it_as_the_answer() {
        var request = AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);

        var outcome = await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);

        outcome.Should().Be(new HerdrButtonOutcome("Escribe tu respuesta.", null));
        request.Verify(x => x.RequestTextAsync(Topic, It.Is<string>(t => t.Contains("«¿En qué formato quieres el informe?»") && t.Contains("5 min")), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyNoKeysSent();

        OnKeys((key, screen) => key switch {
            "3" => AgentAskScreens.WithCursorOnOption(screen, 3),
            "enter" => "● Lo armo en Excel.",
            _ => null
        });
        OnText((text, screen) => screen.Replace("3. Type something.", $"3. {text}", StringComparison.Ordinal));
        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "  Excel  ");

        reply.Should().Be("✍️ Respondí «Excel» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("3", "enter");
        _typed.Should().Equal("Excel");
        sut.ListActive().Single().State.Should().Be("trabajando");
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "otra cosa")).Should().BeNull();
    }

    [Fact]
    public async Task Without_a_reply_prompt_the_request_for_text_goes_as_a_plain_message() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);

        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("✍️ Escribe tu respuesta a «¿En qué formato quieres el informe?»");
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Requester.ConversationId, Owner, "Excel")).Should().NotBeNull();
    }

    [Fact]
    public async Task Other_is_not_pressed_when_the_text_field_does_not_open() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        OnKeys((key, _) => key == "3" ? "● Elegiste algo raro." : null);

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Excel");

        reply.Should().StartWith("⚠️ No pude confirmar en la terminal el campo para escribir");
        _keys.Should().Equal("3");
        _typed.Should().BeEmpty();
    }

    [Fact]
    public async Task Text_from_someone_else_another_conversation_or_too_late_is_not_taken_as_the_answer() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Operator, "Excel")).Should().BeNull();
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Requester.ConversationId, Owner, "Excel")).Should().BeNull();
        _time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Excel")).Should().BeNull();

        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Typed_text_for_a_question_that_changed_is_not_typed_and_the_new_one_is_sent() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        _screen = AgentAskScreens.FirstOfTwo;

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Excel");

        reply.Should().Be("⏱️ La pregunta cambió: te mandé la nueva y no escribí tu texto.");
        VerifyNoKeysSent();
        _sentButtons[^1].Text.Should().Contain("¿Qué color?");
    }

    [Fact]
    public async Task Typed_text_after_the_question_was_answered_with_a_button_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        OnKeys((_, _) => "● Va en PDF.");
        await sut.HandleButtonAsync(Button("1. PDF"), Owner);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Excel")).Should().BeNull();
    }

    [Fact]
    public async Task Typed_text_after_the_question_was_answered_in_the_terminal_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        SetPrueba("working", 12);
        _screen = "● Va en PDF.";
        await sut.TickAsync();

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "agrega tests también")).Should().BeNull();
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Typed_text_while_the_agent_left_the_question_before_the_next_check_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);
        SetPrueba("working", 12);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "agrega tests también")).Should().BeNull();
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Other_in_a_checklist_marks_it_types_the_text_and_sends_the_marks_again() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SecondOfTwoMulti);
        await sut.HandleButtonAsync(Button("☐ ✍️ Otro…"), Owner, TopicRecipient);
        OnKeys((key, _) => key == "4" ? AgentAskScreens.MultiWithCursorOn(4).Replace("4. [ ] Type something", "4. [✔] Type something", StringComparison.Ordinal) : null);
        OnText((text, screen) => screen.Replace("4. [✔] Type something", $"4. [✔] {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, Topic, Owner, "Kiwi");

        reply.Should().Be("✍️ Escribí «Kiwi» en «Otro». Revisa lo marcado y toca «Enviar».");
        _keys.Should().Equal("4");
        _typed.Should().Equal("Kiwi");
        _sentButtons.Should().HaveCount(2);
        _sentButtons[1].Buttons.Select(b => b.Text).Should().Contain("☑ ✍️ Otro…").And.Contain("✅ Enviar");
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");
    }

    [Fact]
    public async Task A_question_asked_in_the_terminal_is_answered_only_by_who_can_write_to_the_session() {
        SetPrueba("blocked", 11);
        _screen = AgentAskScreens.SingleQuestion;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(() => _screen);
        var request = AddTextRequest();
        var sut = CreateSut();
        await sut.PresentBlockedAsync(new HerdrSession(2, _pruebaAgent, "prueba", Writable: true), ChatChannel.Telegram, Topic);

        var denied = await sut.HandleButtonAsync(Button("✍️ Otro…"), Operator, TopicRecipient);
        var allowed = await sut.HandleButtonAsync(Button("✍️ Otro…"), Owner, TopicRecipient);

        denied.Ack.Should().Be("Solo quien puede escribirle a la sesión puede responder.");
        allowed.Ack.Should().Be("Escribe tu respuesta.");
        request.Verify(x => x.RequestTextAsync(Topic, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
