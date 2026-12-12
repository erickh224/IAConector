using AwesomeAssertions;
using IAConector.Application.Modules.ChatCommands;

namespace IAConector.Tests.Modules.ChatCommands;

public class SessionTopicPromptTests {

    [Fact]
    public void Without_a_quote_the_text_goes_as_is() {
        SessionTopicPrompt.Build("corre los tests", null).Should().Be("corre los tests");
    }

    [Fact]
    public void A_quote_goes_first_as_a_block_without_blank_lines() {
        var prompt = SessionTopicPrompt.Build("hazlo", "  Paso 1\n\n  Paso 2  ");

        prompt.Should().Be("En respuesta a:\n> Paso 1\n>   Paso 2\n\nhazlo");
    }

    [Fact]
    public void A_long_quote_is_cut_and_marked() {
        var prompt = SessionTopicPrompt.Build("ok", new string('a', 2000));

        prompt.Should().Contain(" …").And.HaveLength("En respuesta a:\n> ".Length + SessionTopicPrompt.MaxQuoteChars + " …\n\nok".Length);
    }

    [Fact]
    public void A_quote_with_many_lines_keeps_only_the_first_ones() {
        var quoted = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"línea {i}"));

        var prompt = SessionTopicPrompt.Build("ok", quoted);

        prompt.Split('\n').Count(l => l.StartsWith("> ")).Should().Be(SessionTopicPrompt.MaxQuoteLines);
        prompt.Should().Contain("> línea 12 …").And.NotContain("línea 13");
    }

    [Fact]
    public void A_command_never_gets_a_quote_so_it_stays_a_command() {
        SessionTopicPrompt.Build("//compact", "texto citado").Should().Be("/compact");
    }
}
