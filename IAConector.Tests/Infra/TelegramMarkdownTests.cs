using AwesomeAssertions;
using IAConector.Infra.Telegram;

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

    private const string _herdrTable =
        "| Space/pestaña | Tarea y descripción | Pendiente por hacer |\n" +
        "|---|---|---|\n" +
        "| Soportes | Migrar el cálculo de comisiones al nuevo servicio de pagos | Espera que revises el PR y apruebes el merge a main |\n" +
        "| prueba | Script que limpia sesiones huérfanas de herdr cada noche | Nada: terminó y quedó probado en local |";

    [Fact]
    public void ToHtml_WideTable_RendersOneCardPerRowSoItReadsOnAPhone() {
        var html = TelegramMarkdown.ToHtml("Tus sesiones:\n" + _herdrTable);

        html.Should().Be(
            "Tus sesiones:\n" +
            "<b>Soportes</b>\n" +
            "<i>Tarea y descripción:</i> Migrar el cálculo de comisiones al nuevo servicio de pagos\n" +
            "<i>Pendiente por hacer:</i> Espera que revises el PR y apruebes el merge a main\n" +
            "\n" +
            "<b>prueba</b>\n" +
            "<i>Tarea y descripción:</i> Script que limpia sesiones huérfanas de herdr cada noche\n" +
            "<i>Pendiente por hacer:</i> Nada: terminó y quedó probado en local");
        html.Should().NotContain("<pre>");
    }

    [Fact]
    public void ToHtml_TableAtMobileWidth_StaysAlignedAndOneMoreCharBecomesCards() {
        var fits = new string('a', 17);
        var tooWide = new string('a', 18);

        TelegramMarkdown.ToHtml($"| A | B |\n|---|---|\n| {fits} | {fits} |")
            .Should().StartWith("<pre>").And.Contain($"{fits}  {fits}");
        TelegramMarkdown.ToHtml($"| A | B |\n|---|---|\n| {fits} | {tooWide} |")
            .Should().Be($"<b>{fits}</b>\n<i>B:</i> {tooWide}");
    }

    [Fact]
    public void ToHtml_CardCells_KeepInlineFormattingEscapedPipesAndLineBreaks() {
        var html = TelegramMarkdown.ToHtml(
            "| Sesión | Detalle |\n|---|---|\n" +
            "| **api** | Revisa `a\\|b` en [PR](https://x.y/1)<br>Luego despliega en el ambiente de desarrollo |\n" +
            "| web | |");

        html.Should().Be(
            "<b>api</b>\n" +
            "<i>Detalle:</i> Revisa <code>a|b</code> en <a href=\"https://x.y/1\">PR</a>\n" +
            "Luego despliega en el ambiente de desarrollo\n" +
            "\n" +
            "<b>web</b>");
    }

    [Fact]
    public void Split_LongTable_RepeatsHeaderInEveryChunkAndEachChunkFitsAfterConversion() {
        var header = "| Space/pestaña | Tarea y descripción | Pendiente por hacer |\n|---|---|---|";
        var rows = Enumerable.Range(1, 15)
            .Select(i => $"| sesion-{i:00} | Tarea número {i} con una descripción de largo medio para el radar | Espera que revises el resultado {i} y decidas |")
            .ToList();
        const int maxChars = 900;

        var chunks = TelegramMarkdown.Split(header + "\n" + string.Join('\n', rows), maxChars);

        chunks.Count.Should().BeGreaterThan(1);
        foreach(var chunk in chunks) {
            chunk.Should().StartWith(header + "\n");
            chunk.Length.Should().BeLessThanOrEqualTo(maxChars);
            var html = TelegramMarkdown.ToHtml(chunk);
            VisibleText(html).Length.Should().BeLessThanOrEqualTo(maxChars);
            html.Should().NotContain("<b>Space/pestaña</b>");
        }

        chunks.SelectMany(c => c.Split('\n').Skip(2)).Should().Equal(rows);
    }

    [Fact]
    public void Split_KeepsTextGluedToATableTogetherWhenItFits() {
        var markdown = "intro larga para forzar el corte\n\nTus sesiones:\n" + _herdrTable;

        var chunks = TelegramMarkdown.Split(markdown, markdown.Length - 5);

        chunks.Should().Equal("intro larga para forzar el corte", "Tus sesiones:\n" + _herdrTable);
    }

    private static string VisibleText(string html) {
        return System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", string.Empty)
            .Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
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
