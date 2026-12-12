using System.Text;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrTurnButtonsTests {

    private static readonly Guid _transcriptId = Guid.Parse("0f8c2a4e-91b3-4d7a-8e21-5c6f9a0b1d23");
    private static readonly string _transcriptFile = Path.Combine("C:", "Users", "dev", ".claude", "projects", "C--repo", $"{_transcriptId:D}.jsonl");

    [Fact]
    public void A_reference_survives_the_round_trip_and_fits_in_a_telegram_callback() {
        var reference = new HerdrTurnReference(HerdrTurnButtons.PdfAction, _transcriptId, long.MaxValue - 1, long.MaxValue);

        var data = HerdrTurnButtons.Encode(reference);

        Encoding.UTF8.GetByteCount(data).Should().BeLessThanOrEqualTo(HerdrTurnButtons.MaxCallbackBytes);
        HerdrTurnButtons.Parse(data).Should().Be(reference);
    }

    [Theory]
    [InlineData("hd:p:TiqMD7ORek2OIVxvmgsdIw:0:a")]
    [InlineData("ht:x:TiqMD7ORek2OIVxvmgsdIw:0:a")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsd:0:a")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgs!Iw:0:a")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:a:a")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:b:a")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:0:A")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:0:zzzzzzzzzzzzz")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:0")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:0:a:b")]
    [InlineData("ht:p:TiqMD7ORek2OIVxvmgsdIw:0:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Malformed_or_forged_data_is_rejected(string data) {
        HerdrTurnButtons.Parse(data).Should().BeNull();
    }

    [Fact]
    public void The_valid_form_of_the_malformed_cases_parses() {
        HerdrTurnButtons.Parse("ht:p:TiqMD7ORek2OIVxvmgsdIw:0:a").Should().Be(new HerdrTurnReference(HerdrTurnButtons.StepsAction, _transcriptId, 0, 10));
    }

    [Fact]
    public void A_turn_with_steps_and_a_table_gets_both_buttons() {
        var turn = Turn("| a | b |\n|---|---|\n| 1 | 2 |", steps: 3);

        var buttons = HerdrTurnButtons.For(ChatChannel.Telegram, _transcriptFile, turn);

        buttons.Select(b => b.Text).Should().Equal("🔍 Pasos", "📄 PDF");
        HerdrTurnButtons.Parse(buttons[0].CallbackData).Should().Be(new HerdrTurnReference(HerdrTurnButtons.StepsAction, _transcriptId, 100, 900));
        HerdrTurnButtons.Parse(buttons[1].CallbackData)!.Action.Should().Be(HerdrTurnButtons.PdfAction);
    }

    [Fact]
    public void A_short_plain_answer_without_tools_gets_no_buttons() {
        HerdrTurnButtons.For(ChatChannel.Telegram, _transcriptFile, Turn("Listo.", steps: 0)).Should().BeEmpty();
    }

    [Fact]
    public void A_plain_answer_with_tools_gets_only_the_steps_button() {
        HerdrTurnButtons.For(ChatChannel.Telegram, _transcriptFile, Turn("Listo.", steps: 2)).Select(b => b.Text).Should().Equal("🔍 Pasos");
    }

    [Fact]
    public void Channels_other_than_telegram_and_transcripts_not_named_by_session_get_no_buttons() {
        var turn = Turn("```\ncode\n```", steps: 2);

        HerdrTurnButtons.For(ChatChannel.WhatsApp, _transcriptFile, turn).Should().BeEmpty();
        HerdrTurnButtons.For(ChatChannel.Telegram, Path.Combine("C:", "x", "notas.jsonl"), turn).Should().BeEmpty();
        HerdrTurnButtons.For(ChatChannel.Telegram, null, turn).Should().BeEmpty();
        HerdrTurnButtons.For(ChatChannel.Telegram, _transcriptFile, turn with { End = 0 }).Should().BeEmpty();
    }

    [Theory]
    [InlineData("| Caso | Qué |\n| :--- | ---: |\n| a | b |", true)]
    [InlineData("Mira:\n```csharp\nvar x = 1;\n```", true)]
    [InlineData("Una lista:\n- uno\n- dos\n\n---\n\nFin.", false)]
    [InlineData("Listo, corrí los tests.", false)]
    public void A_pdf_is_offered_for_tables_code_or_long_answers(string answer, bool expected) {
        HerdrTurnButtons.WorthAPdf(answer).Should().Be(expected);
        HerdrTurnButtons.WorthAPdf(new string('x', HerdrTurnButtons.LongAnswerChars)).Should().BeTrue();
    }

    private static ClaudeTranscriptTurn Turn(string answer, int steps) {
        return new ClaudeTranscriptTurn("pregunta", answer, steps, [], null, null, false, string.Empty, Start: 100, End: 900);
    }
}
