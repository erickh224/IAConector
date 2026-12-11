using System.Globalization;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

/// <param name="Checked">En una pregunta de selección múltiple, si la casilla está marcada; null en las de una sola opción.</param>
/// <param name="IsFreeText">La opción «Type something»: abre un campo para escribir la respuesta.</param>
internal sealed record AgentAskOption(int Number, string Label, string Description, bool? Checked, bool IsFreeText);

/// <summary>Una pregunta de AskUserQuestion como se ve en la terminal.</summary>
/// <param name="QuestionIndex">Cuál de las <paramref name="QuestionCount"/> preguntas es: la primera pestaña sin responder.</param>
/// <param name="Review">La pestaña final que resume las respuestas y pide enviarlas.</param>
/// <param name="ReviewSummary">En <paramref name="Review"/>, las preguntas con sus respuestas tal como se ven.</param>
/// <param name="CursorOption">La opción donde está el cursor (❯); null si está en «Submit» o no se ve.</param>
internal sealed record AgentAskDialog(
    string Question,
    IReadOnlyList<AgentAskOption> Options,
    bool MultiSelect,
    int QuestionIndex,
    int QuestionCount,
    bool Review,
    string ReviewSummary,
    int? CursorOption,
    bool CursorOnSubmit) {

    public const string SignaturePrefix = "ask ";

    public AgentAskOption? FreeText => Options.LastOrDefault(o => o.IsFreeText);

    /// <summary>Lo que identifica la pregunta: no cambia al mover el cursor ni al marcar casillas.</summary>
    public string Signature {
        get {
            var kind = Review ? "review" : MultiSelect ? "multi" : "single";
            var parts = new List<string> { $"{SignaturePrefix}{QuestionIndex}/{QuestionCount} {kind}", AgentAskReader.Collapse(Question) };
            if(Review) {
                parts.Add(AgentAskReader.Collapse(ReviewSummary));
            }

            parts.AddRange(Options.Select(o => $"{o.Number}. {AgentAskReader.Collapse(o.Label)}"));
            return string.Join('\n', parts);
        }
    }

    public bool IsSameQuestion(AgentAskDialog other) {
        return Review == other.Review && QuestionIndex == other.QuestionIndex && string.Equals(AgentAskReader.Collapse(Question), AgentAskReader.Collapse(other.Question), StringComparison.Ordinal);
    }
}

/// <summary>
/// Lee el diálogo de AskUserQuestion de Claude Code en la pantalla: la barra de pestañas (☐ Color ☐ Frutas ✔ Submit),
/// la pregunta, las opciones numeradas con su descripción, las casillas de la selección múltiple con su «Submit», la
/// opción para escribir y la pestaña de revisión. Lo que viene después de la línea que cierra las opciones («Chat about
/// this») y el pie de teclas no son opciones.
/// <para>
/// La barra tiene que estar justo bajo el marco del diálogo, o traer las flechas o «Submit», y entre ella y las opciones
/// no puede haber otro marco: así una lista de tareas (☐ …) sobre un permiso normal no se toma por una pregunta.
/// </para>
/// </summary>
internal static partial class AgentAskReader {

    private const int ScanLines = 40;
    private const int MaxQuestionLines = 8;
    private const string ReviewTitle = "Review your answers";

    public static AgentAskDialog? Read(string screen) {
        var lines = screen.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(Clean).ToList();
        var scanStart = Math.Max(0, lines.Count - ScanLines);
        var bar = -1;
        for(var i = lines.Count - 1; i >= scanStart; i--) {
            if(TabBarPattern().IsMatch(lines[i])) {
                bar = i;
                break;
            }
        }

        if(bar < 0 || !OpensDialog(lines, bar)) {
            return null;
        }

        var tabs = TabPattern().Matches(lines[bar])
            .Select(m => (Mark: m.Groups["mark"].Value, Label: m.Groups["label"].Value.Trim()))
            .Where(t => !(t.Mark == "✔" && t.Label.Equals("Submit", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var questionCount = Math.Max(1, tabs.Count);
        var firstOpen = tabs.FindIndex(t => t.Mark == "☐");

        var region = lines.Skip(bar + 1).ToList();
        var review = region.Any(l => l.Contains(ReviewTitle, StringComparison.OrdinalIgnoreCase));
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
                cursorOnSubmit = submit.Groups["cursor"].Success;
                continue;
            }

            if(line.Length > 0 && options.Count > 0) {
                var last = options[^1];
                options[^1] = last with { Description = last.Description.Length == 0 ? line : $"{last.Description} {line}" };
            }
        }

        var multiSelect = !review && (hasSubmit || options.Any(o => o.Checked != null));
        if(!review && options.Count > 0 && (FreeTextPattern().IsMatch(options[^1].Label) || (multiSelect && options.Count > 1 && options[^1].Checked == true))) {
            options[^1] = options[^1] with { IsFreeText = true };
        }

        if(options.Count == 0 || (!review && options.All(o => o.IsFreeText))) {
            return null;
        }

        var (question, summary) = review ? SplitReview(heading) : (string.Join('\n', heading.TakeLast(MaxQuestionLines)), string.Empty);
        var questionIndex = review ? questionCount : firstOpen >= 0 ? firstOpen + 1 : 1;
        return new AgentAskDialog(question, options, multiSelect, questionIndex, questionCount, review, summary, cursor, cursorOnSubmit);
    }

    internal static string Collapse(string text) {
        return WhitespacePattern().Replace(text, " ").Trim();
    }

    /// <summary>La pestaña de revisión: lo que hay entre su título y la pregunta final («Ready to submit…?») es el resumen.</summary>
    private static (string Question, string Summary) SplitReview(List<string> heading) {
        var body = heading.Where(l => !l.Contains(ReviewTitle, StringComparison.OrdinalIgnoreCase)).ToList();
        var question = body.Count > 0 && body[^1].EndsWith('?') ? body[^1] : ReviewTitle;
        var summary = question == ReviewTitle ? body : body.Take(body.Count - 1).ToList();
        return (question, string.Join('\n', summary.TakeLast(MaxQuestionLines * 2)));
    }

    private static bool OpensDialog(List<string> lines, int bar) {
        if(lines[bar].Contains('←') || lines[bar].Contains('→') || SubmitTabPattern().IsMatch(lines[bar])) {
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

    [GeneratedRegex(@"(?<mark>[☐☒✔])\s*(?<label>[^☐☒✔→]*)")]
    private static partial Regex TabPattern();

    [GeneratedRegex(@"✔\s*Submit\b", RegexOptions.IgnoreCase)]
    private static partial Regex SubmitTabPattern();

    [GeneratedRegex(@"^(?<cursor>[❯›>]\s*)?(?<number>\d{1,2})\.\s+(?:\[(?<check>.)\]\s*)?(?<label>\S.*)$")]
    private static partial Regex OptionPattern();

    [GeneratedRegex(@"^(?<cursor>[❯›>]\s*)?Submit$", RegexOptions.IgnoreCase)]
    private static partial Regex SubmitPattern();

    [GeneratedRegex(@"^(?:Type something|Other|Otro)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex FreeTextPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
