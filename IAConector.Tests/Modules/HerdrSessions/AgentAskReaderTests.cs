using AwesomeAssertions;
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

    [Fact]
    public void A_real_single_question_reads_its_header_options_and_free_text() {
        var ask = AgentAskReader.Read(AgentAskRealScreens.SingleQuestion)!;

        ask.Question.Should().Be("Which color do you prefer?");
        ask.MultiSelect.Should().BeFalse();
        ask.Review.Should().BeFalse();
        (ask.QuestionIndex, ask.QuestionCount).Should().Be((1, 1));
        ask.Options.Select(o => (o.Number, o.Label, o.Description)).Should().Equal(
            (1, "Red", "Warm color"), (2, "Green", "Calm color"), (3, "Blue", "Cool color"), (4, "Type something else", ""));
        ask.FreeText!.Number.Should().Be(4);
        ask.FreeText.HasTypedText.Should().BeFalse();
        ask.CursorOption.Should().Be(1);
    }

    [Fact]
    public void Text_typed_in_the_real_free_text_field_keeps_it_as_the_field_and_the_signature_unchanged() {
        var signature = AgentAskReader.Read(AgentAskRealScreens.SingleQuestion)!.Signature;

        var inField = AgentAskReader.Read(AgentAskRealScreens.SingleTypedInField)!;
        var leftField = AgentAskReader.Read(AgentAskRealScreens.SingleAfterLeavingField)!;

        inField.FreeText!.Should().Be(new AgentAskOption(4, "Purple", "", null, true, true));
        inField.CursorOption.Should().Be(4);
        leftField.FreeText!.Label.Should().Be("Purple");
        leftField.CursorOption.Should().Be(3);
        inField.Signature.Should().Be(signature);
        leftField.Signature.Should().Be(signature);
    }

    [Fact]
    public void A_real_multi_select_question_has_checks_and_submit() {
        var ask = AgentAskReader.Read(AgentAskRealScreens.MultiSelect)!;

        ask.MultiSelect.Should().BeTrue();
        ask.ConfirmGoesNext.Should().BeFalse();
        ask.Question.Should().Be("Which fruits do you want?");
        ask.Options.Select(o => (o.Label, o.Checked)).Should().Equal(("Apple", false), ("Pear", false), ("Grape", false), ("Type something else", false));
        ask.Options[0].Description.Should().Be("Red fruit");
        ask.FreeText!.Number.Should().Be(4);
        (ask.CursorOption, ask.CursorOnSubmit).Should().Be((1, false));
    }

    [Fact]
    public void The_real_multi_select_reads_the_typed_field_and_the_cursor_on_submit() {
        var typed = AgentAskReader.Read(AgentAskRealScreens.MultiTypedInField)!;
        var onSubmit = AgentAskReader.Read(AgentAskRealScreens.MultiCursorOnSubmit)!;

        typed.Options.Select(o => o.Checked).Should().Equal(false, false, true, true);
        typed.FreeText!.Should().Be(new AgentAskOption(4, "Kiwi", "", true, true, true));
        typed.CursorOption.Should().Be(4);
        (onSubmit.CursorOption, onSubmit.CursorOnSubmit).Should().Be((null, true));
        onSubmit.Signature.Should().Be(AgentAskReader.Read(AgentAskRealScreens.MultiSelect)!.Signature);
    }

    [Fact]
    public void The_real_tab_bar_counts_the_questions_and_the_first_without_a_check_is_the_current_one() {
        var first = AgentAskReader.Read(AgentAskRealScreens.FirstOfTwo)!;
        var second = AgentAskReader.Read(AgentAskRealScreens.SecondOfTwoMulti)!;

        (first.QuestionIndex, first.QuestionCount, first.MultiSelect).Should().Be((1, 2, false));
        first.Question.Should().Be("Which size?");
        first.Options.Select(o => o.Label).Should().Equal("Small", "Large", "Type something else");
        (second.QuestionIndex, second.QuestionCount, second.MultiSelect).Should().Be((2, 2, true));
        second.Question.Should().Be("Which toppings?");
        AgentTurnReader.PermissionSignature(AgentAskRealScreens.FirstOfTwo).Should().StartWith("ask 1/2 single");
        second.Signature.Should().StartWith("ask 2/2 multi");
    }

    [Fact]
    public void With_several_real_questions_the_multi_select_confirms_with_next() {
        var ask = AgentAskReader.Read(AgentAskRealScreens.SecondOfTwoOnNext)!;

        ask.ConfirmGoesNext.Should().BeTrue();
        (ask.CursorOption, ask.CursorOnSubmit).Should().Be((null, true));
        ask.Options.Select(o => o.Checked).Should().Equal(true, false, true, false);
        AgentAskReader.Read(AgentAskRealScreens.SecondOfTwoMulti)!.ConfirmGoesNext.Should().BeTrue();
    }

    [Fact]
    public void A_real_checklist_stays_the_same_question_when_its_tab_gets_a_check_after_marking_a_box() {
        var before = AgentAskReader.Read(AgentAskRealScreens.SecondOfTwoMulti)!;
        var marked = AgentAskReader.Read(AgentAskRealScreens.SecondOfTwoOnNext)!;

        marked.QuestionIndex.Should().Be(2);
        marked.Signature.Should().Be(before.Signature);
        marked.IsSameQuestion(before).Should().BeTrue();
    }

    [Fact]
    public void A_marked_checklist_before_an_open_tab_is_the_answered_tab_not_the_open_one() {
        var screen = AgentAskRealScreens.SecondOfTwoMulti
            .Replace("Ask  Size ✔   Toppings   Submit", "Ask  Toppings ✔   Size   Submit", StringComparison.Ordinal)
            .Replace("1. [ ] Cheese", "1. [✔] Cheese", StringComparison.Ordinal);

        var ask = AgentAskReader.Read(screen)!;

        (ask.QuestionIndex, ask.QuestionCount).Should().Be((1, 2));
    }

    [Fact]
    public void The_real_review_tab_has_no_title_but_its_answers_and_submit_option() {
        var ask = AgentAskReader.Read(AgentAskRealScreens.Review)!;

        ask.Review.Should().BeTrue();
        ask.MultiSelect.Should().BeFalse();
        (ask.QuestionIndex, ask.QuestionCount).Should().Be((2, 2));
        ask.ReviewSummary.Should().Be("Size: Large\nToppings: Cheese, Corn");
        ask.Options.Select(o => (o.Label, o.IsFreeText)).Should().Equal(("Submit answers", false), ("Cancel", false));
        ask.CursorOption.Should().Be(1);
        ask.Signature.Should().StartWith("ask 2/2 review");
    }

    [Fact]
    public void An_answer_ending_in_a_question_mark_stays_in_the_real_review_summary() {
        var screen = AgentAskRealScreens.Review.Replace("Toppings:  Cheese, Corn", "Toppings:  Cheese, why not?", StringComparison.Ordinal);

        var ask = AgentAskReader.Read(screen)!;

        ask.ReviewSummary.Should().Be("Size: Large\nToppings: Cheese, why not?");
    }

    [Fact]
    public void An_ask_header_that_is_not_under_the_dialog_frame_is_not_a_question() {
        var screen = AgentAskRealScreens.SingleQuestion.Replace("  Ask · Color", "● Listo.\n  Ask · Color", StringComparison.Ordinal);

        AgentAskReader.Read(screen).Should().BeNull();
    }
}
