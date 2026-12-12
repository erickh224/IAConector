using System.Text;
using System.Text.RegularExpressions;

namespace IAConector.Infra.Telegram;

public static partial class TelegramMarkdown {

    private const string _fence = "```";
    private const char _codePlaceholder = '\u0001';

    public const int MobileTableWidth = 36;

    public static IReadOnlyList<string> Split(string markdown, int maxChars) {
        var text = (markdown ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
        if(Cost(text) <= maxChars) {
            return [text];
        }

        var chunks = new List<string>();
        var current = new StringBuilder();
        var currentCost = 0;
        foreach(var (unit, separator) in SplitUnits(text, maxChars)) {
            var unitCost = Cost(unit);
            if(current.Length > 0 && currentCost + separator.Length + unitCost > maxChars) {
                chunks.Add(current.ToString().TrimEnd());
                current.Clear();
                currentCost = 0;
            }

            if(unitCost > maxChars) {
                chunks.AddRange(HardSplit(unit, maxChars));
                continue;
            }

            if(current.Length > 0) {
                current.Append(separator);
                currentCost += separator.Length;
            }

            current.Append(unit);
            currentCost += unitCost;
        }

        if(current.Length > 0) {
            chunks.Add(current.ToString().TrimEnd());
        }

        return chunks;
    }

    public static string ToHtml(string markdown) {
        var lines = (markdown ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var output = new List<string>();
        for(var i = 0; i < lines.Length; i++) {
            var line = lines[i];

            if(line.TrimStart().StartsWith(_fence, StringComparison.Ordinal)) {
                var code = new List<string>();
                i++;
                while(i < lines.Length && !lines[i].TrimStart().StartsWith(_fence, StringComparison.Ordinal)) {
                    code.Add(lines[i]);
                    i++;
                }

                output.Add($"<pre>{Escape(string.Join('\n', code))}</pre>");
                continue;
            }

            if(IsTableRow(line)) {
                var rows = new List<string>();
                while(i < lines.Length && IsTableRow(lines[i])) {
                    rows.Add(lines[i]);
                    i++;
                }

                i--;
                output.Add(RenderTable(rows));
                continue;
            }

            if(line.TrimStart().StartsWith("> ", StringComparison.Ordinal) || line.Trim() == ">") {
                var quote = new List<string>();
                while(i < lines.Length && (lines[i].TrimStart().StartsWith("> ", StringComparison.Ordinal) || lines[i].Trim() == ">")) {
                    quote.Add(FormatInline(lines[i].TrimStart().TrimStart('>').TrimStart()));
                    i++;
                }

                i--;
                output.Add($"<blockquote>{string.Join('\n', quote)}</blockquote>");
                continue;
            }

            var heading = HeadingPattern().Match(line);
            if(heading.Success) {
                output.Add($"<b>{FormatInline(heading.Groups["text"].Value.Trim().Trim('*'))}</b>");
                continue;
            }

            if(HorizontalRulePattern().IsMatch(line)) {
                output.Add("──────────");
                continue;
            }

            var bullet = BulletPattern().Match(line);
            if(bullet.Success) {
                output.Add($"{bullet.Groups["indent"].Value}• {FormatInline(bullet.Groups["text"].Value)}");
                continue;
            }

            output.Add(FormatInline(line));
        }

        return string.Join('\n', output);
    }

    private static string FormatInline(string text) {
        var codeSpans = new List<string>();
        var withPlaceholders = InlineCodePattern().Replace(text, match => {
            codeSpans.Add(match.Groups["code"].Value);
            return $"{_codePlaceholder}{codeSpans.Count - 1}{_codePlaceholder}";
        });

        var html = Escape(withPlaceholders);
        html = LinkPattern().Replace(html, match => $"<a href=\"{match.Groups["url"].Value.Replace("\"", "&quot;", StringComparison.Ordinal)}\">{match.Groups["label"].Value}</a>");
        html = BoldPattern().Replace(html, "<b>$2</b>");
        html = StrikePattern().Replace(html, "<s>$1</s>");
        html = ItalicStarPattern().Replace(html, "$1<i>$2</i>");
        html = ItalicUnderscorePattern().Replace(html, "$1<i>$2</i>");

        return CodePlaceholderPattern().Replace(html, match => $"<code>{Escape(codeSpans[int.Parse(match.Groups["index"].Value, System.Globalization.CultureInfo.InvariantCulture)])}</code>");
    }

    private static string RenderTable(IReadOnlyList<string> rows) {
        var cells = ParseTable(rows);
        var plain = cells.Select(row => row.Select(CleanCell).ToArray()).ToList();
        var widths = Enumerable.Range(0, plain[0].Length)
            .Select(column => plain.Max(row => row[column].Length))
            .ToArray();
        var tableWidth = widths.Sum() + 2 * (widths.Length - 1);

        return tableWidth <= MobileTableWidth || cells.Count < 2
            ? $"<pre>{Escape(RenderAligned(plain, widths))}</pre>"
            : RenderCards(cells);
    }

    private static string RenderAligned(IReadOnlyList<string[]> cells, int[] widths) {
        var rendered = new List<string>();
        for(var r = 0; r < cells.Count; r++) {
            rendered.Add(string.Join("  ", cells[r].Select((cell, c) => cell.PadRight(widths[c]))).TrimEnd());
            if(r == 0 && cells.Count > 1) {
                rendered.Add(string.Join("  ", widths.Select(w => new string('─', Math.Max(1, w)))));
            }
        }

        return string.Join('\n', rendered);
    }

    private static string RenderCards(IReadOnlyList<string[]> cells) {
        var headers = cells[0].Select(CleanCell).ToArray();
        var cards = new List<string>();
        foreach(var row in cells.Skip(1)) {
            var lines = new List<string>();
            var title = FormatCell(row[0].Replace("**", string.Empty, StringComparison.Ordinal));
            if(title.Length > 0) {
                lines.Add($"<b>{title}</b>");
            }

            for(var c = title.Length > 0 ? 1 : 0; c < row.Length; c++) {
                var value = FormatCell(row[c]);
                if(value.Length == 0) {
                    continue;
                }

                lines.Add(headers[c].Length > 0 ? $"<i>{Escape(headers[c])}:</i> {value}" : value);
            }

            if(lines.Count > 0) {
                cards.Add(string.Join('\n', lines));
            }
        }

        return string.Join("\n\n", cards);
    }

    private static List<string[]> ParseTable(IReadOnlyList<string> rows) {
        var parsed = rows
            .Where(row => !TableSeparatorPattern().IsMatch(row))
            .Select(row => {
                var inner = row.Trim();
                inner = inner[1..];
                if(inner.EndsWith('|') && !inner.EndsWith("\\|", StringComparison.Ordinal)) {
                    inner = inner[..^1];
                }

                return CellSeparatorPattern().Split(inner)
                    .Select(cell => cell.Replace("\\|", "|", StringComparison.Ordinal).Trim())
                    .ToArray();
            })
            .ToList();

        if(parsed.Count == 0) {
            return [[string.Empty]];
        }

        var columns = parsed.Max(row => row.Length);
        return parsed
            .Select(row => row.Length == columns ? row : [.. row, .. Enumerable.Repeat(string.Empty, columns - row.Length)])
            .ToList();
    }

    private static string FormatCell(string cell) {
        return FormatInline(LineBreakPattern().Replace(cell, "\n").Trim());
    }

    private static string CleanCell(string cell) {
        return LineBreakPattern().Replace(cell, " ").Trim()
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);
    }

    private static bool IsTableRow(string line) {
        var trimmed = line.Trim();
        return trimmed.Length > 1 && trimmed.StartsWith('|') && trimmed.EndsWith('|');
    }

    private static string Escape(string text) {
        return text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
    }

    private static int Cost(string markdown) {
        return Math.Max(markdown.Length, VisibleLength(markdown));
    }

    private static int VisibleLength(string markdown) {
        return HtmlTagPattern().Replace(ToHtml(markdown), string.Empty)
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal)
            .Length;
    }

    private static List<(string Unit, string Separator)> SplitUnits(string text, int maxChars) {
        var units = new List<(string Unit, string Separator)>();
        foreach(var block in SplitBlocks(text)) {
            if(Cost(block) <= maxChars) {
                units.Add((block, "\n\n"));
                continue;
            }

            var separator = "\n\n";
            foreach(var (segment, isTable) in SplitTableSegments(block)) {
                if(!isTable) {
                    units.Add((segment, separator));
                } else {
                    var first = true;
                    foreach(var part in SplitTable(segment.Split('\n'), maxChars)) {
                        units.Add((part, first ? separator : "\n\n"));
                        first = false;
                    }
                }

                separator = "\n";
            }
        }

        return units;
    }

    private static IEnumerable<string> SplitBlocks(string text) {
        var block = new List<string>();
        var inFence = false;
        foreach(var line in text.Split('\n')) {
            if(line.TrimStart().StartsWith(_fence, StringComparison.Ordinal)) {
                inFence = !inFence;
            }

            if(!inFence && line.Trim().Length == 0) {
                if(block.Count > 0) {
                    yield return string.Join('\n', block);
                    block.Clear();
                }

                continue;
            }

            block.Add(line);
        }

        if(block.Count > 0) {
            yield return string.Join('\n', block);
        }
    }

    private static IEnumerable<(string Segment, bool IsTable)> SplitTableSegments(string block) {
        var segment = new List<string>();
        var segmentIsTable = false;
        var inFence = false;
        foreach(var line in block.Split('\n')) {
            var isFenceLine = line.TrimStart().StartsWith(_fence, StringComparison.Ordinal);
            var isTable = !inFence && !isFenceLine && IsTableRow(line);
            if(segment.Count > 0 && isTable != segmentIsTable) {
                yield return (string.Join('\n', segment), segmentIsTable);
                segment.Clear();
            }

            segmentIsTable = isTable;
            segment.Add(line);
            if(isFenceLine) {
                inFence = !inFence;
            }
        }

        if(segment.Count > 0) {
            yield return (string.Join('\n', segment), segmentIsTable);
        }
    }

    private static IEnumerable<string> SplitTable(IReadOnlyList<string> rows, int maxChars) {
        var whole = string.Join('\n', rows);
        if(Cost(whole) <= maxChars || rows.Count < 2) {
            yield return whole;
            yield break;
        }

        var header = new List<string> { rows[0] };
        var start = 1;
        if(TableSeparatorPattern().IsMatch(rows[1])) {
            header.Add(rows[1]);
            start = 2;
        }

        var current = new List<string>();
        for(var i = start; i < rows.Count; i++) {
            if(current.Count > 0 && Cost(string.Join('\n', [.. header, .. current, rows[i]])) > maxChars) {
                yield return string.Join('\n', [.. header, .. current]);
                current.Clear();
            }

            current.Add(rows[i]);
        }

        if(current.Count > 0) {
            yield return string.Join('\n', [.. header, .. current]);
        }
    }

    private static IEnumerable<string> HardSplit(string block, int maxChars) {
        var current = new StringBuilder();
        foreach(var line in block.Split('\n')) {
            if(current.Length > 0 && current.Length + line.Length + 1 > maxChars) {
                yield return current.ToString();
                current.Clear();
            }

            var rest = line;
            while(rest.Length > maxChars) {
                yield return rest[..maxChars];
                rest = rest[maxChars..];
            }

            if(current.Length > 0) {
                current.Append('\n');
            }

            current.Append(rest);
        }

        if(current.Length > 0) {
            yield return current.ToString();
        }
    }

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(?<text>.+)$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^\s{0,3}([-*_])(\s*\1){2,}\s*$")]
    private static partial Regex HorizontalRulePattern();

    [GeneratedRegex(@"^(?<indent>\s*)[-*+]\s+(?<text>.*)$")]
    private static partial Regex BulletPattern();

    [GeneratedRegex(@"`(?<code>[^`\n]+)`")]
    private static partial Regex InlineCodePattern();

    [GeneratedRegex("\u0001(?<index>\\d+)\u0001")]
    private static partial Regex CodePlaceholderPattern();

    [GeneratedRegex(@"\[(?<label>[^\]\n]+)\]\((?<url>https?://[^)\s]+)\)")]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1")]
    private static partial Regex BoldPattern();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~")]
    private static partial Regex StrikePattern();

    [GeneratedRegex(@"(^|[^\w*])\*(?=\S)([^*\n]+?)(?<=\S)\*(?!\w)")]
    private static partial Regex ItalicStarPattern();

    [GeneratedRegex(@"(^|[^\w_])_(?=\S)([^_\n]+?)(?<=\S)_(?!\w)")]
    private static partial Regex ItalicUnderscorePattern();

    [GeneratedRegex(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$")]
    private static partial Regex TableSeparatorPattern();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellSeparatorPattern();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakPattern();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex HtmlTagPattern();
}
