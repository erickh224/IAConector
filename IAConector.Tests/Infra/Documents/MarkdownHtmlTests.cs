using AwesomeAssertions;
using IAConector.Infra.Documents.Pdf;

namespace IAConector.Tests.Infra.Documents;

public class MarkdownHtmlTests {

    [Fact]
    public void The_document_blocks_scripts_and_network_with_its_content_security_policy() {
        var html = MarkdownHtml.BuildDocument("hola", "Título <b>", "Claude Code · 11/12/2026 10:00");

        html.Should().StartWith("<!DOCTYPE html>");
        html.Should().Contain($"<meta http-equiv=\"Content-Security-Policy\" content=\"{MarkdownHtml.ContentSecurityPolicy}\">");
        MarkdownHtml.ContentSecurityPolicy.Should().Contain("default-src 'none'").And.NotContain("script-src");
        html.Should().Contain("<title>Título &lt;b&gt;</title>").And.Contain("<h1>Título &lt;b&gt;</h1>");
        html.Should().NotContain("<script");
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<iframe src=\"file:///C:/Windows/win.ini\"></iframe>")]
    [InlineData("**<script>x</script>**")]
    [InlineData("| a | <svg onload=alert(1)> |\n|---|---|\n| <script> | `</code><script>` |")]
    [InlineData("```html\n<script>alert(1)</script>\n```")]
    [InlineData("> <style>body{display:none}</style>")]
    [InlineData("- <object data=x>\n  - <embed src=x>")]
    [InlineData("<meta http-equiv=\"refresh\" content=\"0;url=https://evil\">")]
    public void Raw_html_in_the_answer_is_escaped_everywhere(string markdown) {
        var body = MarkdownHtml.RenderBody(markdown);

        body.Should().NotContainAny("<script", "<img", "<iframe", "<svg", "<style", "<object", "<embed", "<meta", "onerror=\"", "onload=\"");
        body.Should().Contain("&lt;");
    }

    [Theory]
    [InlineData("[clic](javascript:alert(1))", "clic")]
    [InlineData("[clic](JaVaScRiPt:void)", "clic")]
    [InlineData("[archivo](file:///C:/secreto.txt)", "archivo")]
    [InlineData("[datos](data:text/html,hola)", "datos")]
    public void Links_that_are_not_web_or_mail_become_plain_text(string markdown, string text) {
        var body = MarkdownHtml.RenderBody(markdown);

        body.Should().StartWith($"<p>{text}").And.NotContain("href").And.NotContain("<a");
    }

    [Fact]
    public void A_rule_under_a_line_with_a_pipe_is_not_a_table() {
        MarkdownHtml.RenderBody("a | b\n---").Should().NotContain("<table");
    }

    [Fact]
    public void Web_links_keep_their_address_escaped_inside_the_attribute() {
        var body = MarkdownHtml.RenderBody("[docs](https://example.com/a?x=1&y=__b__)");

        body.Should().Be("<p><a href=\"https://example.com/a?x=1&amp;y=__b__\">docs</a></p>\n");
    }

    [Fact]
    public void Images_are_never_loaded_only_their_alt_text_shows() {
        var body = MarkdownHtml.RenderBody("Mira ![captura del error](C:/Users/dev/secreto.png)");

        body.Should().Be("<p>Mira [captura del error]</p>\n");
    }

    [Fact]
    public void An_image_inside_a_link_shows_its_alt_text_as_the_link_label() {
        MarkdownHtml.RenderBody("[![build](https://ci.example/badge.svg)](https://ci.example/run)")
            .Should().Be("<p><a href=\"https://ci.example/run\">[build]</a></p>\n");
        MarkdownHtml.RenderBody("[![logo](x.png)](javascript:alert(1))").Should().Be("<p>[logo])</p>\n");
    }

    [Fact]
    public void Tables_keep_alignment_escaped_pipes_and_pipes_inside_code() {
        var body = MarkdownHtml.RenderBody("| Caso | Monto | Nota |\n| :--- | ---: | :---: |\n| a \\| b | 10 | `x | y` |\n| solo |");

        body.Should().Contain("<th>Caso</th><th class=\"al-r\">Monto</th><th class=\"al-c\">Nota</th>");
        body.Should().Contain("<td>a | b</td><td class=\"al-r\">10</td><td class=\"al-c\"><code>x | y</code></td>");
        body.Should().Contain("<tr><td>solo</td><td class=\"al-r\"></td><td class=\"al-c\"></td></tr>");
    }

    [Fact]
    public void Tables_with_many_columns_get_the_compact_style() {
        MarkdownHtml.RenderBody("|a|b|c|d|e|f|\n|-|-|-|-|-|-|\n|1|2|3|4|5|6|").Should().StartWith("<table class=\"wide\">");
    }

    [Fact]
    public void Code_blocks_keep_their_text_and_mermaid_shows_as_code_with_a_note() {
        var body = MarkdownHtml.RenderBody("```mermaid\ngraph TD\n  A-->B & C\n```\n\n~~~\nsin cerrar <x>");

        body.Should().Be(
            "<div class=\"diagram\">Diagrama mermaid (se muestra su código)</div>\n" +
            "<pre><code>graph TD\n  A--&gt;B &amp; C</code></pre>\n" +
            "<pre><code>sin cerrar &lt;x&gt;</code></pre>\n");
    }

    [Fact]
    public void Headings_paragraphs_rules_and_inline_formats_render() {
        var body = MarkdownHtml.RenderBody("# Plan #\n\nUno **dos** *tres* _cuatro_ ~~cinco~~ `seis`\nsiete<br>ocho\n\n---\n\nsnake_case_name");

        body.Should().Be(
            "<h1>Plan</h1>\n" +
            "<p>Uno <strong>dos</strong> <em>tres</em> <em>cuatro</em> <del>cinco</del> <code>seis</code><br>\nsiete<br>ocho</p>\n" +
            "<hr>\n" +
            "<p>snake_case_name</p>\n");
    }

    [Fact]
    public void Lists_nest_by_indentation_and_ordered_lists_keep_their_start() {
        var body = MarkdownHtml.RenderBody("3. tres\n4. cuatro\n   - sub a\n     sigue a\n   - sub b\n5. cinco\n\n- otra");

        body.Should().Be(
            "<ol start=\"3\">\n<li>tres</li>\n<li>cuatro\n<ul>\n<li>sub a<br>\nsigue a</li>\n<li>sub b</li>\n</ul>\n</li>\n<li>cinco</li>\n</ol>\n" +
            "<ul>\n<li>otra</li>\n</ul>\n");
    }

    [Fact]
    public void Deep_nesting_is_capped_instead_of_recursing_without_limit() {
        var quotes = MarkdownHtml.RenderBody(new string('>', 500) + " hondo");
        var list = MarkdownHtml.RenderBody(string.Join('\n', Enumerable.Range(0, 300).Select(i => new string(' ', i * 2) + "- nivel")));

        System.Text.RegularExpressions.Regex.Matches(quotes, "<blockquote>").Count.Should().Be(MarkdownHtml.MaxNesting);
        quotes.Should().Contain("hondo");
        System.Text.RegularExpressions.Regex.Matches(list, "<ul>").Count.Should().Be(MarkdownHtml.MaxNesting);
        System.Text.RegularExpressions.Regex.Matches(list, "<li>").Count.Should().Be(300);
    }

    [Fact]
    public void A_huge_line_full_of_markers_renders_quickly_and_escaped() {
        var line = string.Concat(Enumerable.Repeat("**a <b> _c ", 20_000));
        var started = System.Diagnostics.Stopwatch.StartNew();

        var body = MarkdownHtml.RenderBody(line);

        started.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        body.Should().NotContain("<b>").And.NotContain("<strong>");
    }

    [Fact]
    public void Control_characters_and_the_internal_marker_cannot_forge_links() {
        var body = MarkdownHtml.RenderBody("a \u00020\u0002 b [x](https://ok.example) \0");

        body.Should().Be("<p>a  0  b <a href=\"https://ok.example\">x</a> \uFFFD</p>\n");
    }
}
