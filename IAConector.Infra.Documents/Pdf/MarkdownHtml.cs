using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace IAConector.Infra.Documents.Pdf;

public static partial class MarkdownHtml {

    public const string ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";
    public const int MaxNesting = 8;

    private const char _linkMark = '\u0002';
    private const int _tabWidth = 4;
    private const int _wideTableColumns = 5;
    private const int _maxFormattedSegmentChars = 5000;

    private const string _css = """
        @page { size: 120mm 210mm; margin: 8mm; }
        * { box-sizing: border-box; }
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; font: 12.5px/1.5 system-ui, -apple-system, "Segoe UI", Roboto, Arial, "Segoe UI Emoji", "Apple Color Emoji", "Noto Color Emoji", sans-serif; color: #1f2328; overflow-wrap: anywhere; }
        header.doc { border-bottom: 2px solid #d0d7de; padding-bottom: 5px; margin-bottom: 10px; }
        header.doc h1 { font-size: 17px; margin: 0 0 2px; border: 0; }
        header.doc .sub { color: #656d76; font-size: 10.5px; }
        h1, h2, h3, h4, h5, h6 { line-height: 1.25; margin: 14px 0 6px; break-after: avoid; }
        h1 { font-size: 16px; } h2 { font-size: 14.5px; border-bottom: 1px solid #d8dee4; padding-bottom: 2px; } h3 { font-size: 13.5px; }
        h4, h5, h6 { font-size: 12.5px; color: #424a53; }
        p { margin: 0 0 8px; }
        a { color: #0969da; text-decoration: none; }
        ul, ol { margin: 0 0 8px; padding-left: 18px; }
        li { margin: 2px 0; }
        li > ul, li > ol { margin-bottom: 0; }
        blockquote { margin: 0 0 8px; padding: 2px 0 2px 9px; border-left: 3px solid #d0d7de; color: #57606a; }
        hr { border: 0; border-top: 1px solid #d0d7de; margin: 12px 0; }
        del { color: #656d76; }
        code { font-family: ui-monospace, "Cascadia Mono", Consolas, "Courier New", monospace; font-size: 10px; background: #eff1f3; border-radius: 3px; padding: 1px 3px; }
        pre { background: #f6f8fa; border: 1px solid #e1e4e8; border-radius: 4px; padding: 6px 8px; margin: 0 0 8px; white-space: pre-wrap; overflow-wrap: anywhere; }
        pre code { background: none; padding: 0; font-size: 10px; line-height: 1.4; }
        .diagram { color: #656d76; font-size: 10px; margin: 0 0 2px; }
        table { border-collapse: collapse; width: 100%; font-size: 10.5px; line-height: 1.35; margin: 0 0 8px; }
        table.wide { font-size: 9.5px; }
        th, td { border: 1px solid #d0d7de; padding: 3px 5px; text-align: left; vertical-align: top; overflow-wrap: anywhere; }
        th { background: #f6f8fa; font-weight: 600; }
        tr { break-inside: avoid; }
        .al-r { text-align: right; } .al-c { text-align: center; }
        """;

    public static string BuildDocument(string markdown, string title, string subtitle) {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"es\">\n<head>\n<meta charset=\"utf-8\">\n");
        html.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"").Append(ContentSecurityPolicy).Append("\">\n");
        html.Append("<title>").Append(Escape(title)).Append("</title>\n<style>\n").Append(_css).Append("\n</style>\n</head>\n<body>\n");
        html.Append("<header class=\"doc\"><h1>").Append(Escape(title)).Append("</h1>");
        if(subtitle.Length > 0) {
            html.Append("<div class=\"sub\">").Append(Escape(subtitle)).Append("</div>");
        }

        html.Append("</header>\n<main>\n").Append(RenderBody(markdown)).Append("</main>\n</body>\n</html>\n");
        return html.ToString();
    }

    public static string RenderBody(string markdown) {
        var lines = (markdown ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var html = new StringBuilder();
        RenderBlocks(lines, html, 0);
        return html.ToString();
    }

    public static string Escape(string text) {
        var escaped = new StringBuilder(text.Length + 16);
        foreach(var c in text) {
            escaped.Append(c switch {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                '\0' => "�",
                _ => c.ToString()
            });
        }

        return escaped.ToString();
    }

    private static void RenderBlocks(IReadOnlyList<string> lines, StringBuilder html, int depth) {
        var i = 0;
        while(i < lines.Count) {
            var line = lines[i];
            if(string.IsNullOrWhiteSpace(line)) {
                i++;
            } else if(FenceOpen().Match(line) is { Success: true } fence) {
                i = RenderFence(lines, i, fence, html);
            } else if(Heading().Match(line) is { Success: true } heading) {
                var level = heading.Groups["marks"].Length;
                html.Append(CultureInfo.InvariantCulture, $"<h{level}>{Inline(heading.Groups["text"].Value)}</h{level}>\n");
                i++;
            } else if(Rule().IsMatch(line)) {
                html.Append("<hr>\n");
                i++;
            } else if(StartsTable(lines, i)) {
                i = RenderTable(lines, i, html);
            } else if(Quote().IsMatch(line)) {
                i = RenderQuote(lines, i, html, depth);
            } else if(ListItem().IsMatch(line)) {
                i = RenderList(lines, i, html);
            } else {
                i = RenderParagraph(lines, i, html);
            }
        }
    }

    private static bool StartsBlock(IReadOnlyList<string> lines, int index) {
        var line = lines[index];
        return string.IsNullOrWhiteSpace(line) || FenceOpen().IsMatch(line) || Heading().IsMatch(line) || Rule().IsMatch(line)
            || Quote().IsMatch(line) || ListItem().IsMatch(line) || StartsTable(lines, index);
    }

    private static bool StartsTable(IReadOnlyList<string> lines, int index) {
        return index + 1 < lines.Count && lines[index].Contains('|') && TableDelimiter().IsMatch(lines[index + 1])
            && Cells(lines[index]).Count == Cells(lines[index + 1]).Count;
    }

    private static int RenderParagraph(IReadOnlyList<string> lines, int start, StringBuilder html) {
        var parts = new List<string> { Inline(lines[start].Trim()) };
        var i = start + 1;
        while(i < lines.Count && !StartsBlock(lines, i)) {
            parts.Add(Inline(lines[i].Trim()));
            i++;
        }

        html.Append("<p>").AppendJoin("<br>\n", parts).Append("</p>\n");
        return i;
    }

    private static int RenderFence(IReadOnlyList<string> lines, int start, Match open, StringBuilder html) {
        var marker = open.Groups["fence"].Value;
        var indent = open.Groups["indent"].Length;
        var language = open.Groups["info"].Value.Trim().Split(' ', 2)[0].ToLowerInvariant();
        var code = new List<string>();
        var i = start + 1;
        while(i < lines.Count && !Closes(lines[i], marker)) {
            code.Add(StripIndent(lines[i], indent));
            i++;
        }

        if(language == "mermaid") {
            html.Append("<div class=\"diagram\">Diagrama mermaid (se muestra su código)</div>\n");
        }

        html.Append("<pre><code>").Append(Escape(string.Join('\n', code))).Append("</code></pre>\n");
        return Math.Min(i + 1, lines.Count);
    }

    private static bool Closes(string line, string marker) {
        var trimmed = line.Trim();
        return trimmed.Length >= marker.Length && trimmed.All(c => c == marker[0]) && line.Length - line.TrimStart().Length <= 3;
    }

    private static string StripIndent(string line, int indent) {
        var strip = 0;
        while(strip < indent && strip < line.Length && line[strip] == ' ') {
            strip++;
        }

        return line[strip..];
    }

    private static int RenderQuote(IReadOnlyList<string> lines, int start, StringBuilder html, int depth) {
        var inner = new List<string>();
        var i = start;
        while(i < lines.Count && Quote().Match(lines[i]) is { Success: true } quoted) {
            inner.Add(quoted.Groups["rest"].Value);
            i++;
        }

        if(depth >= MaxNesting) {
            html.Append("<p>").AppendJoin("<br>\n", inner.Select(line => Inline(line.Trim()))).Append("</p>\n");
            return i;
        }

        html.Append("<blockquote>\n");
        RenderBlocks(inner, html, depth + 1);
        html.Append("</blockquote>\n");
        return i;
    }

    private static int RenderList(IReadOnlyList<string> lines, int start, StringBuilder html) {
        var items = new List<ListEntry>();
        var i = start;
        while(i < lines.Count) {
            if(ListItem().Match(lines[i]) is { Success: true } item) {
                var marker = item.Groups["marker"].Value;
                var ordered = char.IsDigit(marker[0]);
                var number = ordered ? int.Parse(marker[..^1], CultureInfo.InvariantCulture) : 1;
                items.Add(new ListEntry(Width(item.Groups["indent"].Value), ordered, number, [item.Groups["text"].Value.Trim()]));
                i++;
            } else if(!string.IsNullOrWhiteSpace(lines[i]) && Width(Leading(lines[i])) >= 2 && !FenceOpen().IsMatch(lines[i])) {
                items[^1].Lines.Add(lines[i].Trim());
                i++;
            } else if(string.IsNullOrWhiteSpace(lines[i]) && i + 1 < lines.Count && (ListItem().IsMatch(lines[i + 1]) || Width(Leading(lines[i + 1])) >= 2)) {
                i++;
            } else {
                break;
            }
        }

        var index = 0;
        while(index < items.Count) {
            RenderListLevel(items, ref index, html, 0);
        }

        return i;
    }

    private static void RenderListLevel(List<ListEntry> items, ref int index, StringBuilder html, int depth) {
        var first = items[index];
        var tag = first.Ordered ? "ol" : "ul";
        html.Append('<').Append(tag);
        if(first.Ordered && first.Number != 1) {
            html.Append(CultureInfo.InvariantCulture, $" start=\"{first.Number}\"");
        }

        html.Append(">\n");
        while(index < items.Count && items[index].Indent >= first.Indent && items[index].Ordered == first.Ordered) {
            var item = items[index];
            html.Append("<li>").AppendJoin("<br>\n", item.Lines.Select(Inline));
            index++;
            if(index < items.Count && items[index].Indent > first.Indent + 1 && depth + 1 < MaxNesting) {
                html.Append('\n');
                while(index < items.Count && items[index].Indent > first.Indent + 1) {
                    RenderListLevel(items, ref index, html, depth + 1);
                }
            }

            html.Append("</li>\n");
        }

        html.Append("</").Append(tag).Append(">\n");
    }

    private static string Leading(string line) {
        return line[..(line.Length - line.TrimStart().Length)];
    }

    private static int Width(string whitespace) {
        return whitespace.Sum(c => c == '\t' ? _tabWidth : 1);
    }

    private static int RenderTable(IReadOnlyList<string> lines, int start, StringBuilder html) {
        var header = Cells(lines[start]);
        var alignments = Cells(lines[start + 1]).Select(Alignment).ToList();
        var columns = header.Count;
        html.Append(columns > _wideTableColumns ? "<table class=\"wide\">" : "<table>").Append("<thead><tr>");
        for(var c = 0; c < columns; c++) {
            html.Append("<th").Append(AlignClass(alignments, c)).Append('>').Append(Inline(header[c])).Append("</th>");
        }

        html.Append("</tr></thead>\n<tbody>\n");
        var i = start + 2;
        while(i < lines.Count && !string.IsNullOrWhiteSpace(lines[i]) && lines[i].Contains('|')) {
            var cells = Cells(lines[i]);
            html.Append("<tr>");
            for(var c = 0; c < columns; c++) {
                html.Append("<td").Append(AlignClass(alignments, c)).Append('>').Append(c < cells.Count ? Inline(cells[c]) : string.Empty).Append("</td>");
            }

            html.Append("</tr>\n");
            i++;
        }

        html.Append("</tbody></table>\n");
        return i;
    }

    private static List<string> Cells(string row) {
        var text = row.Trim();
        if(text.StartsWith('|')) {
            text = text[1..];
        }

        if(text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal)) {
            text = text[..^1];
        }

        var cells = new List<string>();
        var cell = new StringBuilder();
        var inCode = false;
        for(var i = 0; i < text.Length; i++) {
            var c = text[i];
            if(c == '\\' && i + 1 < text.Length && text[i + 1] == '|') {
                cell.Append('|');
                i++;
            } else if(c == '`') {
                inCode = !inCode;
                cell.Append(c);
            } else if(c == '|' && !inCode) {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            } else {
                cell.Append(c);
            }
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    private static char Alignment(string delimiter) {
        var left = delimiter.StartsWith(':');
        var right = delimiter.EndsWith(':');
        return left && right ? 'c' : right ? 'r' : 'l';
    }

    private static string AlignClass(List<char> alignments, int column) {
        return column < alignments.Count && alignments[column] != 'l' ? $" class=\"al-{alignments[column]}\"" : string.Empty;
    }

    public static string Inline(string text) {
        var html = new StringBuilder();
        var i = 0;
        while(i < text.Length) {
            if(text[i] != '`') {
                var next = text.IndexOf('`', i);
                var end = next < 0 ? text.Length : next;
                html.Append(Emphasis(text[i..end]));
                i = end;
                continue;
            }

            var run = 0;
            while(i + run < text.Length && text[i + run] == '`') {
                run++;
            }

            var close = text.IndexOf(new string('`', run), i + run, StringComparison.Ordinal);
            if(close < 0) {
                html.Append(Escape(text.Substring(i, run)));
                i += run;
                continue;
            }

            html.Append("<code>").Append(Escape(text[(i + run)..close].Trim())).Append("</code>");
            i = close + run;
        }

        return html.ToString();
    }

    private static string Emphasis(string segment) {
        var text = LineBreakTag().Replace(Escape(segment.Replace(_linkMark, ' ')), "<br>");
        if(segment.Length > _maxFormattedSegmentChars) {
            return text;
        }

        try {
            return Format(text);
        } catch(RegexMatchTimeoutException) {
            return text;
        }
    }

    private static string Format(string text) {
        var links = new List<string>();
        text = Image().Replace(text, m => Hold(links, $"[{m.Groups["alt"].Value}]"));
        text = Link().Replace(text, m => {
            var label = Release(links, m.Groups["label"].Value);
            return Hold(links, SafeUrl(m.Groups["url"].Value) ? $"<a href=\"{m.Groups["url"].Value}\">{label}</a>" : label);
        });
        text = Bold().Replace(text, "<strong>$2</strong>");
        text = Strike().Replace(text, "<del>$1</del>");
        text = ItalicStar().Replace(text, "$1<em>$2</em>");
        text = ItalicUnderscore().Replace(text, "$1<em>$2</em>");
        return Release(links, text);
    }

    private static string Release(List<string> links, string text) {
        return LinkPlaceholder().Replace(text, m => links[int.Parse(m.Groups["index"].Value, CultureInfo.InvariantCulture)]);
    }

    private static string Hold(List<string> links, string html) {
        links.Add(html);
        return $"{_linkMark}{links.Count - 1}{_linkMark}";
    }

    private static bool SafeUrl(string url) {
        return url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ListEntry(int Indent, bool Ordered, int Number, List<string> Lines);

    [GeneratedRegex(@"^(?<indent> {0,3})(?<fence>`{3,}|~{3,})(?<info>[^`]*)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FenceOpen();

    [GeneratedRegex(@"^ {0,3}(?<marks>#{1,6})[ \t]+(?<text>.*?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^ {0,3}([-*_])([ \t]*\1){2,}[ \t]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Rule();

    [GeneratedRegex(@"^ {0,3}>[ ]?(?<rest>.*)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Quote();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<marker>[-*+]|\d{1,9}[.)])[ \t]+(?<text>.*)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableDelimiter();

    [GeneratedRegex(@"&lt;br\s*/?&gt;", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex(@"!\[(?<alt>[^\]\n]*)\]\((?<url>[^)\s]*)\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Image();

    [GeneratedRegex(@"\[(?<label>[^\]\n]+)\]\((?<url>[^)\s]+)\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Link();

    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Bold();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Strike();

    [GeneratedRegex(@"(^|[^\w*])\*(?=\S)([^*\n]+?)(?<=\S)\*(?!\w)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ItalicStar();

    [GeneratedRegex(@"(^|[^\w_])_(?=\S)([^_\n]+?)(?<=\S)_(?!\w)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ItalicUnderscore();

    [GeneratedRegex("\u0002(?<index>\\d+)\u0002", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkPlaceholder();
}
