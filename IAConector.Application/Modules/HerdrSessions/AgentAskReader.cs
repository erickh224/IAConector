using System.Globalization;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed record AgentAskOption(int Number, string Label, string Description, bool? Checked, bool IsFreeText, bool HasTypedText = false);

internal sealed record AgentAskDialog(
    string Question,
    IReadOnlyList<AgentAskOption> Options,
    bool MultiSelect,
    int QuestionIndex,
    int QuestionCount,
    bool Review,
    string ReviewSummary,
    int? CursorOption,
    bool CursorOnSubmit,
    bool ConfirmGoesNext = false) {

    public const string SignaturePrefix = "ask ";
    private const string _freeTextSignature = "✍️";

    public AgentAskOption? FreeText => Options.LastOrDefault(o => o.IsFreeText);

    public string Signature {
        get {
            var kind = Review ? "review" : MultiSelect ? "multi" : "single";
            var parts = new List<string> { $"{SignaturePrefix}{QuestionIndex}/{QuestionCount} {kind}", AgentAskReader.Collapse(Question) };
            if(Review) {
                parts.Add(AgentAskReader.Collapse(ReviewSummary));
            }

            parts.AddRange(Options.Select(o => $"{o.Number}. {(o.IsFreeText ? _freeTextSignature : AgentAskReader.Collapse(o.Label))}"));
            return string.Join('\n', parts);
        }
    }

    public bool IsSameQuestion(AgentAskDialog other) {
        return Review == other.Review && QuestionCount == other.QuestionCount && string.Equals(AgentAskReader.Collapse(Question), AgentAskReader.Collapse(other.Question), StringComparison.Ordinal);
    }
}

internal static partial class AgentAskReader {

    private const int _scanLines = 40;
    private const int _maxQuestionLines = 8;
    private const string _reviewTitle = "Review your answers";
    private const string _submitAnswersOption = "Submit answers";
    private const string _cancelOption = "Cancel";
    private const string _submitTab = "Submit";

    public static AgentAskDialog? Read(string screen) {
        var lines = screen.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(Clean).ToList();
        var scanStart = Math.Max(0, lines.Count - _scanLines);
        var bar = -1;
        for(var i = lines.Count - 1; i >= scanStart; i--) {
            if(TabBarPattern().IsMatch(lines[i]) || AskHeaderPattern().IsMatch(lines[i])) {
                bar = i;
                break;
            }
        }

        if(bar < 0 || !OpensDialog(lines, bar)) {
            return null;
        }

        var askHeader = AskHeaderPattern().Match(lines[bar]);
        var tabs = askHeader.Success ? AskTabs(askHeader) : LegacyTabs(lines[bar]);
        var questionCount = Math.Max(1, tabs.Count);
        var firstOpen = tabs.FindIndex(t => !t.Answered);

        var region = lines.Skip(bar + 1).ToList();
        var heading = new List<string>();
        var index = 0;
        for(; index < region.Count; index++) {
            if(OptionPattern().IsMatch(region[index])) {
                break;
            }

            if(IsFrame(region[index])) {
                return null;
            }

            if(region[index].Length > 0) {
                heading.Add(region[index]);
            }
        }

        var options = new List<AgentAskOption>();
        int? cursor = null;
        var cursorOnSubmit = false;
        var hasSubmit = false;
        var goesNext = false;
        for(; index < region.Count; index++) {
            var line = region[index];
            if(IsFrame(line) || IsFooter(line)) {
                break;
            }

            var option = OptionPattern().Match(line);
            if(option.Success) {
                var number = int.Parse(option.Groups["number"].Value, CultureInfo.InvariantCulture);
                if(number != options.Count + 1) {
                    return null;
                }

                bool? isChecked = option.Groups["check"].Success ? option.Groups["check"].Value != " " : null;
                var label = option.Groups["label"].Value.Trim();
                options.Add(new AgentAskOption(number, label, string.Empty, isChecked, false));
                if(option.Groups["cursor"].Success) {
                    cursor = number;
                }

                continue;
            }

            var submit = SubmitPattern().Match(line);
            if(submit.Success) {
                hasSubmit = true;
                goesNext = submit.Groups["label"].Value.Equals("Next", StringComparison.OrdinalIgnoreCase);
                cursorOnSubmit = submit.Groups["cursor"].Success;
                continue;
            }

            if(line.Length > 0 && options.Count > 0) {
                var last = options[^1];
                options[^1] = last with { Description = last.Description.Length == 0 ? line : $"{last.Description} {line}" };
            }
        }

        var review = region.Any(l => l.Contains(_reviewTitle, StringComparison.OrdinalIgnoreCase)) || (askHeader.Success && questionCount > 1 && IsReviewChoice(options));
        var multiSelect = !review && (hasSubmit || options.Any(o => o.Checked != null));
        if(!review && options.Count > 0) {
            var last = options[^1];
            var placeholder = FreeTextPattern().IsMatch(last.Label);
            if(placeholder || askHeader.Success || (multiSelect && options.Count > 1 && last.Checked == true)) {
                options[^1] = last with { IsFreeText = true, HasTypedText = !placeholder };
            }
        }

        if(options.Count == 0 || (!review && options.All(o => o.IsFreeText))) {
            return null;
        }

        var (question, summary) = review ? SplitReview(heading) : (string.Join('\n', heading.TakeLast(_maxQuestionLines)), string.Empty);
        var answeredRun = firstOpen >= 0 ? firstOpen : tabs.Count;
        var questionIndex = review ? questionCount
            : askHeader.Success && multiSelect && answeredRun > 0 && options.Any(o => o.Checked == true) ? answeredRun
            : firstOpen >= 0 ? firstOpen + 1 : 1;
        return new AgentAskDialog(question, options, multiSelect, questionIndex, questionCount, review, summary, cursor, cursorOnSubmit, multiSelect && goesNext);
    }

    internal static string Collapse(string text) {
        return WhitespacePattern().Replace(text, " ").Trim();
    }

    private static (string Question, string Summary) SplitReview(List<string> heading) {
        var body = heading.Where(l => !l.Contains(_reviewTitle, StringComparison.OrdinalIgnoreCase)).ToList();
        var titled = body.Count < heading.Count;
        var question = titled && body.Count > 0 && body[^1].EndsWith('?') ? body[^1] : _reviewTitle;
        var summary = question == _reviewTitle ? body : body.Take(body.Count - 1).ToList();
        return (question, string.Join('\n', summary.TakeLast(_maxQuestionLines * 2).Select(Collapse)));
    }

    private static List<(string Label, bool Answered)> AskTabs(Match header) {
        if(header.Groups["single"].Success) {
            return [(header.Groups["single"].Value.Trim(), false)];
        }

        return TabGapPattern().Split(header.Groups["tabs"].Value.Trim())
            .Where(t => t.Length > 0 && !t.Equals(_submitTab, StringComparison.OrdinalIgnoreCase))
            .Select(t => (t.TrimEnd('✔').Trim(), t.EndsWith('✔')))
            .ToList();
    }

    private static List<(string Label, bool Answered)> LegacyTabs(string bar) {
        return TabPattern().Matches(bar)
            .Select(m => (Mark: m.Groups["mark"].Value, Label: m.Groups["label"].Value.Trim()))
            .Where(t => !(t.Mark == "✔" && t.Label.Equals(_submitTab, StringComparison.OrdinalIgnoreCase)))
            .Select(t => (t.Label, t.Mark != "☐"))
            .ToList();
    }

    private static bool IsReviewChoice(List<AgentAskOption> options) {
        return options.Count == 2
            && options[0].Label.Equals(_submitAnswersOption, StringComparison.OrdinalIgnoreCase)
            && options[1].Label.Equals(_cancelOption, StringComparison.OrdinalIgnoreCase);
    }

    private static bool OpensDialog(List<string> lines, int bar) {
        if(TabBarPattern().IsMatch(lines[bar]) && (lines[bar].Contains('←') || lines[bar].Contains('→') || SubmitTabPattern().IsMatch(lines[bar]))) {
            return true;
        }

        for(var i = bar - 1; i >= 0; i--) {
            if(lines[i].Length > 0) {
                return IsFrame(lines[i]);
            }
        }

        return true;
    }

    private static bool IsFrame(string line) {
        return line.StartsWith('╭') || line.StartsWith('╰') || line.TakeWhile(c => c is '─' or '━' or '═' or '╌').Count() >= 8;
    }

    private static bool IsFooter(string line) {
        return line.Contains("Esc to cancel", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Enter to ", StringComparison.OrdinalIgnoreCase);
    }

    private static string Clean(string line) {
        return line.Trim().Trim('│').Trim();
    }

    [GeneratedRegex(@"^(?:←\s*)?[☐☒✔]\s")]
    private static partial Regex TabBarPattern();

    [GeneratedRegex(@"^Ask(?:\s+·\s+(?<single>\S.*)|(?<tabs>\s{2,}\S.*))$")]
    private static partial Regex AskHeaderPattern();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex TabGapPattern();

    [GeneratedRegex(@"(?<mark>[☐☒✔])\s*(?<label>[^☐☒✔→]*)")]
    private static partial Regex TabPattern();

    [GeneratedRegex(@"✔\s*Submit\b", RegexOptions.IgnoreCase)]
    private static partial Regex SubmitTabPattern();

    [GeneratedRegex(@"^(?<cursor>[❯›>]\s*)?(?<number>\d{1,2})\.\s+(?:\[(?<check>.)\]\s*)?(?<label>\S.*)$")]
    private static partial Regex OptionPattern();

    [GeneratedRegex(@"^(?<cursor>[❯›>]\s*)?(?<label>Submit|Next)$", RegexOptions.IgnoreCase)]
    private static partial Regex SubmitPattern();

    [GeneratedRegex(@"^(?:Type something(?: else)?|Other|Otro)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex FreeTextPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
