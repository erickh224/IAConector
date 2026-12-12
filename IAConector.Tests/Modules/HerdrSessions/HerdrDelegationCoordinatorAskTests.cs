using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Preguntas de AskUserQuestion respondidas con botones: opciones, casillas, «Otro…» con texto, varias pestañas y la revisión.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private static readonly ChatRecipient _topicRecipient = new(ChatChannel.Telegram, _topic);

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
        _herdrClientMock.Setup(x => x.TypeWithoutSubmittingAsync("w1:p2", It.IsAny<string>(), It.IsAny<CancellationToken>()))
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

        var outcome = await sut.HandleButtonAsync(Button("2. Markdown"), _owner);

        outcome.Should().Be(new HerdrButtonOutcome("Enviado.", "▶️ Respondí «2. Markdown» en prueba. Te aviso cuando termine."));
        _keys.Should().Equal("2");
        sut.ListActive().Single().State.Should().Be("trabajando");
    }

    [Fact]
    public async Task A_moved_cursor_does_not_make_the_buttons_stale() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        OnKeys((key, _) => key == "1" ? "● Sigo." : null);
        _screen = AgentAskScreens.WithCursorOnOption(AgentAskScreens.FirstOfTwo, 2);

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), _owner);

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

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), _owner);

        outcome.Ack.Should().Be("Enviado.");
        _keys.Should().Equal("up", "1");
    }

    [Fact]
    public async Task No_option_number_is_pressed_while_the_cursor_stays_in_the_text_field() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        OnKeys((_, _) => null);
        _screen = AgentAskScreens.WithCursorOnOption(AgentAskScreens.FirstOfTwo, 3);

        var outcome = await sut.HandleButtonAsync(Button("1. Rojo"), _owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().Equal("up", "up");
    }

    [Fact]
    public async Task A_checkbox_is_not_toggled_by_typing_its_number_in_the_text_field() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(4));
        OnKeys((key, screen) => key == "up" ? AgentAskScreens.MultiWithCursorOn(3) : Toggle(key, screen));

        var outcome = await sut.HandleButtonAsync(Button("☐ Pera"), _owner);

        outcome.Ack.Should().Be("Marcada.");
        _keys.Should().Equal("up", "2");
    }

    [Fact]
    public async Task A_real_option_named_other_gets_its_own_button_and_other_types_in_the_text_field() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithRealOther);
        _sentButtons.Single().Buttons.Select(b => b.Text).Should().Equal("1. Rojo", "2. Verde", "3. Otro", "✍️ Otro…", "Esc (cancelar)");
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((key, screen) => key switch {
            "4" => AgentAskScreens.WithCursorOnOption(screen, 4),
            "enter" => "● Uso azul.",
            _ => null
        });
        OnText((text, screen) => screen.Replace("4. Type something.", $"4. {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Azul");

        reply.Should().Be("✍️ Respondí «Azul» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("4", "enter");
        _typed.Should().Equal("Azul");
    }

    [Fact]
    public async Task The_real_option_named_other_is_answered_with_its_number() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithRealOther);
        OnKeys((key, _) => key == "3" ? "● Dime cuál." : null);

        var outcome = await sut.HandleButtonAsync(Button("3. Otro"), _owner);

        outcome.ReplacementText.Should().Be("▶️ Respondí «3. Otro» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("3");
    }

    [Fact]
    public async Task Other_does_not_press_its_number_when_the_cursor_is_already_in_the_text_field() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.WithCursorOnOption(AgentAskScreens.SingleQuestion, 3));
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((key, _) => key == "enter" ? "● Lo armo en Excel." : null);
        OnText((text, screen) => screen.Replace("3. Type something.", $"3. {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Excel");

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

        var outcome = await sut.HandleButtonAsync(Button("2. Verde"), _owner);

        outcome.ReplacementText.Should().Be("▶️ Respondí «2. Verde» en prueba. Te mandé la siguiente.");
        _sentButtons.Should().HaveCount(2);
        var (text, buttons) = _sentButtons[1];
        text.Should().Contain("te pregunta (2 de 2)").And.Contain("¿Qué frutas?").And.Contain("1. Manzana — Fruta manzana").And.EndWith("Marca una o varias y toca «Enviar».");
        buttons.Select(b => b.Text).Should().Equal("☑ Manzana", "☐ Pera", "☑ Uva", "☐ ✍️ Otro…", "✅ Enviar", "Esc (cancelar)");
        buttons.Should().OnlyContain(b => b.CallbackData.Contains(".2:"));
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");

        var stale = await sut.HandleButtonAsync(first.Buttons[0].CallbackData, _owner);

        stale.Ack.Should().Be("Ese botón venció.");
        _keys.Should().Equal("2");
    }

    [Fact]
    public async Task A_checkbox_is_toggled_in_the_terminal_and_the_same_message_shows_the_new_marks() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SecondOfTwoMulti);
        var original = _sentButtons.Single().Buttons;
        OnKeys(Toggle);
        var pera = Button("☐ Pera");

        var marked = await sut.HandleButtonAsync(pera, _owner);
        var unmarked = await sut.HandleButtonAsync(pera, _owner);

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

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), _owner);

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

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), _owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().HaveCount(12).And.OnlyContain(k => k == "down");
    }

    [Fact]
    public async Task Send_stops_when_the_question_changes_while_moving_the_cursor() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.MultiWithCursorOn(1));
        OnKeys((key, _) => key == "down" ? "● El agente siguió solo." : null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), _owner);

        outcome.Ack.Should().Be("No pude mover el cursor.");
        _keys.Should().Equal("down");
    }

    [Fact]
    public async Task The_review_is_submitted_with_its_submit_option() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.Review);
        OnKeys((key, _) => key == "enter" ? "● Gracias: sigo con Verde y Manzana, Uva." : null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar respuestas"), _owner);

        _keys.Should().Equal("enter");
        outcome.ReplacementText.Should().Be("▶️ Envié tus respuestas a prueba. Te aviso cuando termine.");
        sut.ListActive().Single().State.Should().Be("trabajando");
    }

    [Fact]
    public async Task Esc_cancels_the_question() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        OnKeys((_, _) => "● Entendido, no hago el informe.");

        var outcome = await sut.HandleButtonAsync(Button("Esc (cancelar)"), _owner);

        _keys.Should().Equal("esc");
        outcome.ReplacementText.Should().Be("▶️ Cancelé la pregunta en prueba.");
    }

    [Fact]
    public async Task A_button_of_a_question_that_changed_presses_nothing_and_sends_the_current_one() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.FirstOfTwo);
        var verde = Button("2. Verde");
        _screen = AgentAskScreens.SecondOfTwoMulti;

        var outcome = await sut.HandleButtonAsync(verde, _owner);

        outcome.Ack.Should().Be("La pregunta cambió: te mandé la nueva.");
        VerifyNoKeysSent();
        _sentButtons[^1].Text.Should().Contain("¿Qué frutas?");
    }

    [Fact]
    public async Task Other_asks_for_the_text_where_it_was_pressed_and_types_it_as_the_answer() {
        var request = AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);

        var outcome = await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);

        outcome.Should().Be(new HerdrButtonOutcome("Escribe tu respuesta.", null));
        request.Verify(x => x.RequestTextAsync(_topic, It.Is<string>(t => t.Contains("«¿En qué formato quieres el informe?»") && t.Contains("5 min")), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyNoKeysSent();

        OnKeys((key, screen) => key switch {
            "3" => AgentAskScreens.WithCursorOnOption(screen, 3),
            "enter" => "● Lo armo en Excel.",
            _ => null
        });
        OnText((text, screen) => screen.Replace("3. Type something.", $"3. {text}", StringComparison.Ordinal));
        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "  Excel  ");

        reply.Should().Be("✍️ Respondí «Excel» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("3", "enter");
        _typed.Should().Equal("Excel");
        sut.ListActive().Single().State.Should().Be("trabajando");
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "otra cosa")).Should().BeNull();
    }

    [Fact]
    public async Task Without_a_reply_prompt_the_request_for_text_goes_as_a_plain_message() {
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);

        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("✍️ Escribe tu respuesta a «¿En qué formato quieres el informe?»");
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _requester.ConversationId, _owner, "Excel")).Should().NotBeNull();
    }

    [Fact]
    public async Task Other_is_not_pressed_when_the_text_field_does_not_open() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((key, _) => key == "3" ? "● Elegiste algo raro." : null);

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Excel");

        reply.Should().StartWith("⚠️ No pude confirmar en la terminal el campo para escribir");
        _keys.Should().Equal("3");
        _typed.Should().BeEmpty();
    }

    [Fact]
    public async Task Text_from_someone_else_another_conversation_or_too_late_is_not_taken_as_the_answer() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _operator, "Excel")).Should().BeNull();
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _requester.ConversationId, _owner, "Excel")).Should().BeNull();
        _time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Excel")).Should().BeNull();

        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Typed_text_for_a_question_that_changed_is_not_typed_and_the_new_one_is_sent() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        _screen = AgentAskScreens.FirstOfTwo;

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Excel");

        reply.Should().Be("⏱️ La pregunta cambió: te mandé la nueva y no escribí tu texto.");
        VerifyNoKeysSent();
        _sentButtons[^1].Text.Should().Contain("¿Qué color?");
    }

    [Fact]
    public async Task Typed_text_after_the_question_was_answered_with_a_button_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((_, _) => "● Va en PDF.");
        await sut.HandleButtonAsync(Button("1. PDF"), _owner);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Excel")).Should().BeNull();
    }

    [Fact]
    public async Task Typed_text_after_the_question_was_answered_in_the_terminal_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        SetPrueba("working", 12);
        _screen = "● Va en PDF.";
        await sut.TickAsync();

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "agrega tests también")).Should().BeNull();
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Typed_text_while_the_agent_left_the_question_before_the_next_check_reaches_the_agent_as_usual() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        SetPrueba("working", 12);

        (await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "agrega tests también")).Should().BeNull();
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task Other_in_a_checklist_marks_it_types_the_text_and_sends_the_marks_again() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskScreens.SecondOfTwoMulti);
        await sut.HandleButtonAsync(Button("☐ ✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((key, _) => key == "4" ? AgentAskScreens.MultiWithCursorOn(4).Replace("4. [ ] Type something", "4. [✔] Type something", StringComparison.Ordinal) : null);
        OnText((text, screen) => screen.Replace("4. [✔] Type something", $"4. [✔] {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Kiwi");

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
        await sut.PresentBlockedAsync(new HerdrSession(2, _pruebaAgent, "prueba", Writable: true), ChatChannel.Telegram, _topic);

        var denied = await sut.HandleButtonAsync(Button("✍️ Otro…"), _operator, _topicRecipient);
        var allowed = await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);

        denied.Ack.Should().Be("Solo quien puede escribirle a la sesión puede responder.");
        allowed.Ack.Should().Be("Escribe tu respuesta.");
        request.Verify(x => x.RequestTextAsync(_topic, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_real_question_gets_a_button_per_option_without_the_free_text_row() {
        await BlockedWithButtonsAsync(AgentAskRealScreens.SingleQuestion);

        var (text, buttons) = _sentButtons.Should().ContainSingle().Subject;
        text.Should().StartWith("❓ prueba (#2) te pregunta:\n\nWhich color do you prefer?").And.Contain("3. Blue — Cool color").And.NotContain("Type something");
        buttons.Select(b => b.Text).Should().Equal("1. Red", "2. Green", "3. Blue", "✍️ Otro…", "Esc (cancelar)");
    }

    [Fact]
    public async Task In_a_real_question_an_option_is_pressed_after_leaving_the_text_field_that_already_has_text() {
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.SingleTypedInField);
        OnKeys((key, _) => key switch {
            "up" => AgentAskRealScreens.SingleAfterLeavingField,
            "2" => "● Answered Claude's questions:",
            _ => null
        });

        var outcome = await sut.HandleButtonAsync(Button("2. Green"), _owner);

        outcome.Ack.Should().Be("Enviado.");
        _keys.Should().Equal("up", "2");
    }

    [Fact]
    public async Task In_a_real_question_other_opens_the_empty_field_types_and_submits_with_enter() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.SingleQuestion);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((key, screen) => key switch {
            "4" => AgentAskRealScreens.WithCursorOn(screen, "4."),
            "enter" => "● Answered Claude's questions:\n  ⎿  · Which color do you prefer? → Lemonade",
            _ => null
        });
        OnText((text, screen) => screen.Replace("4. Type something else", $"4. {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Lemonade");

        reply.Should().Be("✍️ Respondí «Lemonade» en prueba. Te aviso cuando termine.");
        _keys.Should().Equal("4", "enter");
        _typed.Should().Equal("Lemonade");
    }

    [Fact]
    public async Task Other_does_not_type_in_a_real_field_that_already_has_text() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.SingleAfterLeavingField);
        await sut.HandleButtonAsync(Button("✍️ Otro…"), _owner, _topicRecipient);
        OnKeys((_, _) => null);

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Lemonade");

        reply.Should().StartWith("⚠️ El campo para escribir ya tiene texto en la terminal");
        VerifyNoKeysSent();
        _typed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_real_single_multi_select_question_is_sent_with_its_submit_row() {
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.MultiSelect);
        var rows = new[] { "1.", "2.", "3.", "4.", "Submit" };
        var cursor = 0;
        OnKeys((key, screen) => key switch {
            "down" => AgentAskRealScreens.WithCursorOn(screen, rows[++cursor]),
            "enter" when rows[cursor] == "Submit" => "● Answered Claude's questions:",
            _ => Toggle(key, screen)
        });

        _sentButtons.Single().Buttons.Select(b => b.Text).Should().Equal("☐ Apple", "☐ Pear", "☐ Grape", "☐ ✍️ Otro…", "✅ Enviar", "Esc (cancelar)");
        (await sut.HandleButtonAsync(Button("☐ Grape"), _owner)).Ack.Should().Be("Marcada.");
        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar"), _owner);

        _keys.Should().Equal("3", "down", "down", "down", "down", "enter");
        outcome.ReplacementText.Should().Be("▶️ Envié lo que marcaste en prueba. Te aviso cuando termine.");
    }

    [Fact]
    public async Task Other_in_a_real_checklist_marks_it_moves_to_the_field_and_types() {
        AddTextRequest();
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.MultiSelect);
        await sut.HandleButtonAsync(Button("☐ ✍️ Otro…"), _owner, _topicRecipient);
        var rows = new[] { "1.", "2.", "3.", "4.", "Submit" };
        var cursor = 0;
        OnKeys((key, screen) => key == "down" ? AgentAskRealScreens.WithCursorOn(screen, rows[++cursor]) : Toggle(key, screen));
        OnText((text, screen) => screen.Replace("4. [✔] Type something else", $"4. [✔] {text}", StringComparison.Ordinal));

        var reply = await sut.AnswerWithTextAsync(ChatChannel.Telegram, _topic, _owner, "Kiwi");

        reply.Should().Be("✍️ Escribí «Kiwi» en «Otro». Revisa lo marcado y toca «Enviar».");
        _keys.Should().Equal("4", "down", "down", "down");
        _typed.Should().Equal("Kiwi");
        _sentButtons[^1].Buttons.Select(b => b.Text).Should().Contain("☑ ✍️ Otro…");
    }

    [Fact]
    public async Task Real_tabs_go_from_the_first_question_to_the_checklist_with_next_and_then_to_the_review() {
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.FirstOfTwo);
        var rows = new[] { "1.", "2.", "3.", "4.", "Next" };
        var cursor = 0;
        OnKeys((key, screen) => key switch {
            "2" when screen == AgentAskRealScreens.FirstOfTwo => AgentAskRealScreens.SecondOfTwoMulti,
            "down" => AgentAskRealScreens.WithCursorOn(screen, rows[++cursor]),
            "enter" when rows[cursor] == "Next" => AgentAskRealScreens.Review,
            _ => Toggle(key, screen).Replace("Toppings   Submit", "Toppings ✔   Submit", StringComparison.Ordinal)
        });

        var first = await sut.HandleButtonAsync(Button("2. Large"), _owner);
        var (text, buttons) = _sentButtons[^1];
        var sentBeforeMarking = _sentButtons.Count;
        var marked = await sut.HandleButtonAsync(Button("☐ Cheese"), _owner);
        var next = await sut.HandleButtonAsync(Button("➡️ Siguiente"), _owner);

        first.ReplacementText.Should().Be("▶️ Respondí «2. Large» en prueba. Te mandé la siguiente.");
        text.Should().Contain("te pregunta (2 de 2)").And.EndWith("Marca una o varias y toca «Siguiente».");
        marked.Ack.Should().Be("Marcada.");
        marked.ReplacementText.Should().Contain("te pregunta (2 de 2)");
        _sentButtons.Should().HaveCount(sentBeforeMarking + 1);
        buttons.Select(b => b.Text).Should().Equal("☐ Cheese", "☐ Ham", "☐ Corn", "☐ ✍️ Otro…", "➡️ Siguiente", "Esc (cancelar)");
        _keys.Should().Equal("2", "1", "down", "down", "down", "down", "enter");
        next.ReplacementText.Should().Be("▶️ Pasé a la siguiente pregunta en prueba con lo que marcaste. Te mandé la siguiente.");
        var (review, reviewButtons) = _sentButtons[^1];
        review.Should().Contain("Size: Large\nToppings: Cheese, Corn");
        reviewButtons.Select(b => b.Text).Should().Equal("✅ Enviar respuestas", "✖ Cancelar");
    }

    [Fact]
    public async Task The_real_review_is_submitted_with_enter_on_submit_answers() {
        var sut = await BlockedWithButtonsAsync(AgentAskRealScreens.Review);
        OnKeys((key, _) => key == "enter" ? "● Answered Claude's questions:" : null);

        var outcome = await sut.HandleButtonAsync(Button("✅ Enviar respuestas"), _owner);

        _keys.Should().Equal("enter");
        outcome.ReplacementText.Should().Be("▶️ Envié tus respuestas a prueba. Te aviso cuando termine.");
    }
}
