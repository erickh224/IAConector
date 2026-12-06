using System.Text;
using System.Text.RegularExpressions;

namespace Maxxa.Infra.Telegram;

public static partial class TelegramMarkdown {

    private const string Fence = "```";
    private const char CodePlaceholder = '\u0001';

    public static IReadOnlyList<string> Split(string markdown, int maxChars) {
        var text = (markdown ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
        if(text.Length <= maxChars) {
            return [text];
        }

        var chunks = new List<string>();
        var current = new StringBuilder();
        foreach(var block in SplitBlocks(text)) {
            if(current.Length > 0 && current.Length + block.Length + 2 > maxChars) {
                chunks.Add(current.ToString().TrimEnd());
                current.Clear();
            }

            if(block.Length > maxChars) {
                foreach(var piece in HardSplit(block, maxChars)) {
                    chunks.Add(piece);
                }

                continue;
            }

            if(current.Length > 0) {
                current.Append("\n\n");
            }

            current.Append(block);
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

            if(line.TrimStart().StartsWith(Fence, StringComparison.Ordinal)) {
                var code = new List<string>();
                i++;
                while(i < lines.Length && !lines[i].TrimStart().StartsWith(Fence, StringComparison.Ordinal)) {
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
                output.Add($"<pre>{Escape(RenderTable(rows))}</pre>");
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
            return $"{CodePlaceholder}{codeSpans.Count - 1}{CodePlaceholder}";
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
        var cells = rows
            .Where(row => !TableSeparatorPattern().IsMatch(row))
            .Select(row => row.Trim().Trim('|').Split('|').Select(cell => CleanCell(cell)).ToArray())
            .ToList();
        var columns = cells.Max(row => row.Length);
        var widths = Enumerable.Range(0, columns)
            .Select(column => cells.Max(row => column < row.Length ? row[column].Length : 0))
            .ToArray();

        var rendered = new List<string>();
        for(var r = 0; r < cells.Count; r++) {
            rendered.Add(string.Join("  ", Enumerable.Range(0, columns).Select(c => (c < cells[r].Length ? cells[r][c] : string.Empty).PadRight(widths[c]))).TrimEnd());
            if(r == 0 && cells.Count > 1) {
                rendered.Add(string.Join("  ", widths.Select(w => new string('─', Math.Max(1, w)))));
            }
        }

        return string.Join('\n', rendered);
    }

    private static string CleanCell(string cell) {
        return cell.Trim().Replace("**", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal);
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

    private static IEnumerable<string> SplitBlocks(string text) {
        var lines = text.Split('\n');
        var block = new List<string>();
        var inFence = false;
        foreach(var line in lines) {
            if(line.TrimStart().StartsWith(Fence, StringComparison.Ordinal)) {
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
}
