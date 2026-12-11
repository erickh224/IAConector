using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class AgentAskReaderTests {

    [Fact]
    public void A_single_question_has_its_options_descriptions_and_free_text() {
        var ask = AgentAskReader.Read(AgentAskScreens.SingleQuestion)!;

        ask.Question.Should().Be("¿En qué formato quieres el informe?");
        ask.MultiSelect.Should().BeFalse();
        ask.Review.Should().BeFalse();
        (ask.QuestionIndex, ask.QuestionCount).Should().Be((1, 1));
        ask.Options.Select(o => (o.Number, o.Label, o.Description)).Should().Equal((1, "PDF", "Listo para imprimir"), (2, "Markdown", "Fácil de editar"), (3, "Type something.", ""));
        ask.FreeText!.Number.Should().Be(3);
        ask.CursorOption.Should().Be(1);
    }

    [Fact]
    public void Chat_about_this_and_the_key_footer_are_not_options() {
        var ask = AgentAskReader.Read(AgentAskScreens.FirstOfTwo)!;

        ask.Options.Select(o => o.Label).Should().Equal("Rojo", "Verde", "Type something.");
        ask.Options.Last().Description.Should().BeEmpty();
    }

    [Fact]
    public void The_question_below_the_tabs_wins_over_a_numbered_list_in_the_prompt_above() {
        var ask = AgentAskReader.Read(AgentAskScreens.FirstOfTwo)!;

        ask.Question.Should().Be("¿Qué color?");
        (ask.QuestionIndex, ask.QuestionCount).Should().Be((1, 2));
    }

    [Fact]
    public void A_multi_select_question_reads_its_checks_and_knows_the_current_tab() {
        var ask = AgentAskReader.Read(AgentAskScreens.SecondOfTwoMulti)!;

        ask.MultiSelect.Should().BeTrue();
        (ask.QuestionIndex, ask.QuestionCount).Should().Be((2, 2));
        ask.Options.Select(o => (o.Label, o.Checked)).Should().Equal(("Manzana", true), ("Pera", false), ("Uva", true), ("Type something", false));
        ask.Options[0].Description.Should().Be("Fruta manzana");
        ask.FreeText!.Number.Should().Be(4);
        ask.CursorOption.Should().Be(1);
        ask.CursorOnSubmit.Should().BeFalse();
    }

    [Fact]
    public void The_cursor_on_submit_is_read() {
        var ask = AgentAskReader.Read(AgentAskScreens.MultiWithCursorOn(0))!;

        ask.CursorOption.Should().BeNull();
        ask.CursorOnSubmit.Should().BeTrue();
    }

    [Fact]
    public void The_signature_ignores_the_cursor_and_the_checks_but_not_the_question() {
        var signature = AgentAskReader.Read(AgentAskScreens.SecondOfTwoMulti)!.Signature;
        var toggled = AgentAskScreens.SecondOfTwoMulti.Replace("2. [ ] Pera", "2. [✔] Pera", StringComparison.Ordinal);

        AgentAskReader.Read(AgentAskScreens.MultiWithCursorOn(0))!.Signature.Should().Be(signature);
        AgentAskReader.Read(toggled)!.Signature.Should().Be(signature);
        AgentAskReader.Read(AgentAskScreens.FirstOfTwo)!.Signature.Should().NotBe(signature);
    }

    [Fact]
    public void The_review_tab_has_its_summary_and_submit_option() {
        var ask = AgentAskReader.Read(AgentAskScreens.Review)!;

        ask.Review.Should().BeTrue();
        ask.MultiSelect.Should().BeFalse();
        ask.Question.Should().Be("Ready to submit your answers?");
        ask.ReviewSummary.Should().Be("● ¿Qué color?\n→ Verde\n● ¿Qué frutas?\n→ Manzana, Uva");
        ask.Options.Select(o => o.Label).Should().Equal("Submit answers", "Cancel");
        ask.CursorOption.Should().Be(1);
    }

    [Fact]
    public void A_typed_answer_in_the_last_checked_option_is_still_the_free_text_option() {
        var typed = AgentAskScreens.SecondOfTwoMulti.Replace("4. [ ] Type something", "4. [✔] Kiwi", StringComparison.Ordinal);

        var ask = AgentAskReader.Read(typed)!;

        ask.FreeText!.Label.Should().Be("Kiwi");
    }

    [Fact]
    public void An_option_named_other_is_a_real_option_when_the_free_text_field_comes_after_it() {
        var ask = AgentAskReader.Read(AgentAskScreens.WithRealOther)!;

        ask.Options.Select(o => (o.Label, o.IsFreeText)).Should().Equal(("Rojo", false), ("Verde", false), ("Otro", false), ("Type something.", true));
        ask.FreeText!.Number.Should().Be(4);
    }

    [Fact]
    public void Only_the_last_option_can_be_the_free_text_field() {
        var screen = AgentAskScreens.WithRealOther.Replace("  3. Otro\n     Uno que no esté en la lista\n  4. Type something.", "  3. Other\n  4. Other", StringComparison.Ordinal);

        AgentAskReader.Read(screen)!.Options.Where(o => o.IsFreeText).Select(o => o.Number).Should().Equal(4);
    }

    [Fact]
    public void A_permission_prompt_is_not_a_question() {
        AgentAskReader.Read("Do you want to proceed?\n❯ 1. Yes\n  2. No").Should().BeNull();
    }

    [Fact]
    public void A_todo_list_above_a_permission_prompt_is_not_a_question() {
        AgentAskReader.Read(AgentAskScreens.TodosOverPermission).Should().BeNull();
        AgentTurnReader.ReadPermissionPrompt(AgentAskScreens.TodosOverPermission)!.Options.Should().HaveCount(2);
    }

    [Fact]
    public void A_box_border_around_the_dialog_is_ignored() {
        var boxed = string.Join('\n', AgentAskScreens.SingleQuestion.Split('\n').Select(l => $"│ {l} │"));

        var ask = AgentAskReader.Read(boxed)!;

        ask.Options.Select(o => o.Label).Should().Equal("PDF", "Markdown", "Type something.");
    }

    [Fact]
    public void The_permission_signature_of_a_question_screen_is_the_question_signature() {
        var ask = AgentAskReader.Read(AgentAskScreens.FirstOfTwo)!;

        AgentTurnReader.PermissionSignature(AgentAskScreens.FirstOfTwo).Should().Be(ask.Signature).And.StartWith("ask 1/2 single");
    }
}
