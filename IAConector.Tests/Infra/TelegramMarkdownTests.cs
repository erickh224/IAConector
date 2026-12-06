using FluentAssertions;
using Maxxa.Infra.Telegram;

namespace IAConector.Tests.Infra;

public class TelegramMarkdownTests {

    [Fact]
    public void ToHtml_ConvertsInlineFormattingAndEscapesHtml() {
        var html = TelegramMarkdown.ToHtml("**Estado:** listo, *casi* `a<b` y [Linear](https://linear.app/x?a=1&b=2) en snake_case_name");

        html.Should().Be("<b>Estado:</b> listo, <i>casi</i> <code>a&lt;b</code> y <a href=\"https://linear.app/x?a=1&amp;b=2\">Linear</a> en snake_case_name");
    }

    [Fact]
    public void ToHtml_ConvertsHeadingsBulletsAndCodeBlocks() {
        var html = TelegramMarkdown.ToHtml("## Resumen\n- uno\n- **dos**\n```csharp\nvar x = a < b;\n```");

        html.Should().Be("<b>Resumen</b>\n• uno\n• <b>dos</b>\n<pre>var x = a &lt; b;</pre>");
    }

    [Fact]
    public void ToHtml_RendersTablesAsAlignedMonospaceBlock() {
        var html = TelegramMarkdown.ToHtml("| Sesión | Estado |\n|---|---|\n| **prueba** | libre |\n| Soportes | trabajando |");

        html.Should().Be(
            "<pre>Sesión    Estado\n" +
            "────────  ──────────\n" +
            "prueba    libre\n" +
            "Soportes  trabajando</pre>");
    }

    [Fact]
    public void ToHtml_KeepsAccentsAndEmojisReadable() {
        TelegramMarkdown.ToHtml("👋 Acción en la pestaña").Should().Be("👋 Acción en la pestaña");
    }

    [Fact]
    public void Split_CutsBetweenParagraphsAndNeverInsideCodeBlocks() {
        var markdown = "párrafo uno\n\n```\nlínea 1\n\nlínea 2\n```\n\npárrafo tres";

        var chunks = TelegramMarkdown.Split(markdown, 30);

        chunks.Should().Equal("párrafo uno", "```\nlínea 1\n\nlínea 2\n```", "párrafo tres");
    }

    [Fact]
    public void Split_ShortText_ReturnsSingleChunk() {
        TelegramMarkdown.Split("hola", 100).Should().Equal("hola");
    }
}
