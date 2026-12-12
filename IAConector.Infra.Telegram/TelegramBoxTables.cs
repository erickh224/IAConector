using System.Text;

namespace IAConector.Infra.Telegram;

public static class TelegramBoxTables {

    public const int MaxTableColumns = 3;
    public const int MaxTableCellChars = 80;

    private const string _fence = "```";
    private const string _horizontals = "─━═╌╍┄┅┈┉";
    private const string _verticals = "│┃║";
    private const string _topCorners = "┌╭┏╔";
    private const string _midTees = "├┣╠╞╟";
    private const string _bottomCorners = "└╰┗╚";
    private const string _columnJoints = "┬┼┴┳╋┻╦╬╩╤╪╧╥╫╨";
    private const string _otherBorderChars = "┐┤┘╮╯┓┫┛╗╣╝╡╢";

    public static string ToMarkdown(string text, out bool converted) {
        converted = false;
        if(string.IsNullOrEmpty(text) || !text.Any(c => _topCorners.Contains(c))) {
            return text ?? string.Empty;
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var output = new List<string>();
        for(var i = 0; i < lines.Length; i++) {
            if(lines[i].TrimStart().StartsWith(_fence, StringComparison.Ordinal)) {
                var close = Array.FindIndex(lines, i + 1, l => l.TrimStart().StartsWith(_fence, StringComparison.Ordinal));
                var end = close < 0 ? lines.Length - 1 : close;
                var inner = lines[(i + 1)..(close < 0 ? lines.Length : close)].Where(l => l.Trim().Length > 0).ToArray();
                if(close > 0 && TryReadTable(inner, 0, out var fencedEnd, out var fenced) && fencedEnd == inner.Length - 1) {
                    AppendBlock(output, Render(fenced), lines, end);
                    converted = true;
                } else {
                    output.AddRange(lines[i..(end + 1)]);
                }

                i = end;
                continue;
            }

            if(TryReadTable(lines, i, out var last, out var table)) {
                AppendBlock(output, Render(table), lines, last);
                converted = true;
                i = last;
                continue;
            }

            output.Add(lines[i]);
        }

        return converted ? string.Join('\n', output) : text;
    }

    private static bool TryReadTable(IReadOnlyList<string> lines, int start, out int last, out List<string[]> rows) {
        last = start;
        rows = [];
        var top = lines[start].Trim();
        if(top.Length == 0 || !_topCorners.Contains(top[0]) || !IsBorder(top)) {
            return false;
        }

        var columns = top.Count(c => _columnJoints.Contains(c)) + 1;
        if(columns < 2) {
            return false;
        }

        var segments = new List<List<string[]>> { new() };
        var separators = 0;
        var i = start + 1;
        for(; i < lines.Count; i++) {
            var line = lines[i].Trim();
            if(IsBorder(line)) {
                if(_bottomCorners.Contains(line[0])) {
                    break;
                }

                if(_midTees.Contains(line[0])) {
                    separators++;
                    segments.Add([]);
                    continue;
                }

                i--;
                break;
            }

            if(!line.Any(c => _verticals.Contains(c))) {
                i--;
                break;
            }

            segments[^1].Add(SplitCells(line, columns));
        }

        last = Math.Min(i, lines.Count - 1);
        rows = GroupRows(segments.Where(s => s.Count > 0).ToList(), separators);
        return rows.Count > 0;
    }

    private static List<string[]> GroupRows(List<List<string[]>> segments, int separators) {
        if(segments.Count == 0) {
            return [];
        }

        var rows = new List<string[]>();
        if(separators >= 2) {
            rows.AddRange(segments.Select(Merge));
            return rows;
        }

        var body = segments.Skip(1).SelectMany(s => s).ToList();
        if(separators == 0) {
            rows.Add(segments[0][0]);
            body = segments[0].Skip(1).ToList();
        } else {
            rows.Add(Merge(segments[0]));
        }

        var current = new List<string[]>();
        foreach(var line in body) {
            if(current.Count > 0 && line[0].Length > 0) {
                rows.Add(Merge(current));
                current.Clear();
            }

            current.Add(line);
        }

        if(current.Count > 0) {
            rows.Add(Merge(current));
        }

        return rows;
    }

    private static string[] Merge(IReadOnlyList<string[]> lines) {
        return Enumerable.Range(0, lines[0].Length)
            .Select(c => string.Join(' ', lines.Select(l => l[c]).Where(part => part.Length > 0)))
            .ToArray();
    }

    private static string[] SplitCells(string line, int columns) {
        var parts = line.Split(_verticals.ToCharArray());
        if(parts.Length == columns + 2) {
            parts = parts[1..^1];
        } else if(parts.Length == columns + 1) {
            parts = _verticals.Contains(line[0]) && parts[0].Trim().Length == 0 ? parts[1..] : parts[..^1];
        }

        var cells = parts.Select(p => p.Trim()).ToList();
        while(cells.Count < columns) {
            cells.Add(string.Empty);
        }

        return cells.Take(columns).ToArray();
    }

    private static bool IsBorder(string line) {
        return line.Length > 1
            && line.Any(c => _horizontals.Contains(c))
            && line.All(c => _horizontals.Contains(c) || _topCorners.Contains(c) || _midTees.Contains(c) || _bottomCorners.Contains(c)
                || _columnJoints.Contains(c) || _otherBorderChars.Contains(c) || c == ' ');
    }

    private static List<string> Render(IReadOnlyList<string[]> rows) {
        var columns = rows[0].Length;
        var fitsAsTable = columns <= MaxTableColumns && rows.All(r => r.All(cell => cell.Length < MaxTableCellChars));
        return fitsAsTable ? RenderTable(rows) : RenderList(rows);
    }

    private static List<string> RenderTable(IReadOnlyList<string[]> rows) {
        var lines = new List<string> {
            Row(rows[0]),
            "|" + string.Concat(Enumerable.Repeat("---|", rows[0].Length))
        };
        lines.AddRange(rows.Skip(1).Select(Row));
        return lines;

        static string Row(string[] cells) {
            return "| " + string.Join(" | ", cells.Select(c => c.Replace("|", "\\|", StringComparison.Ordinal))) + " |";
        }
    }

    private static List<string> RenderList(IReadOnlyList<string[]> rows) {
        var headers = rows[0];
        var lines = new List<string>();
        foreach(var row in rows.Skip(1)) {
            var item = new StringBuilder("- ");
            if(row[0].Length > 0) {
                item.Append("**").Append(row[0]).Append(":** ");
            }

            var rest = Enumerable.Range(1, row.Length - 1)
                .Where(c => row[c].Length > 0)
                .Select(c => c == 1 || headers[c].Length == 0 ? row[c] : $"_{headers[c]}:_ {row[c]}");
            item.Append(string.Join(" · ", rest));
            lines.Add(item.ToString().TrimEnd());
        }

        return lines;
    }

    private static void AppendBlock(List<string> output, List<string> block, IReadOnlyList<string> lines, int last) {
        if(output.Count > 0 && output[^1].Trim().Length > 0) {
            output.Add(string.Empty);
        }

        output.AddRange(block);
        if(last + 1 < lines.Count && lines[last + 1].Trim().Length > 0) {
            output.Add(string.Empty);
        }
    }
}
