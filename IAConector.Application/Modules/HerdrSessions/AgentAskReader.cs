using System.Globalization;
using System.Text.RegularExpressions;

namespace IAConector.Application.Modules.HerdrSessions;

/// <param name="Checked">En una pregunta de selección múltiple, si la casilla está marcada; null en las de una sola opción.</param>
/// <param name="IsFreeText">La opción «Type something»: abre un campo para escribir la respuesta.</param>
/// <param name="HasTypedText">En la opción para escribir, el campo ya tiene texto: se ve en lugar de «Type something».</param>
internal sealed record AgentAskOption(int Number, string Label, string Description, bool? Checked, bool IsFreeText, bool HasTypedText = false);

/// <summary>Una pregunta de AskUserQuestion como se ve en la terminal.</summary>
/// <param name="QuestionIndex">Cuál de las <paramref name="QuestionCount"/> preguntas es: la primera pestaña sin responder.</param>
/// <param name="Review">La pestaña final que resume las respuestas y pide enviarlas.</param>
/// <param name="ReviewSummary">En <paramref name="Review"/>, las preguntas con sus respuestas tal como se ven.</param>
/// <param name="CursorOption">La opción donde está el cursor (❯); null si está en «Submit» o no se ve.</param>
/// <param name="ConfirmGoesNext">En una selección múltiple con varias preguntas, la fila para confirmar dice «Next»: lleva a la siguiente pestaña.</param>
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
    private const string FreeTextSignature = "✍️";

    public AgentAskOption? FreeText => Options.LastOrDefault(o => o.IsFreeText);

    /// <summary>Lo que identifica la pregunta: no cambia al mover el cursor ni al marcar casillas.</summary>
    public string Signature {
        get {
            var kind = Review ? "review" : MultiSelect ? "multi" : "single";
            var parts = new List<string> { $"{SignaturePrefix}{QuestionIndex}/{QuestionCount} {kind}", AgentAskReader.Collapse(Question) };
            if(Review) {
                parts.Add(AgentAskReader.Collapse(ReviewSummary));
            }

            parts.AddRange(Options.Select(o => $"{o.Number}. {(o.IsFreeText ? FreeTextSignature : AgentAskReader.Collapse(o.Label))}"));
            return string.Join('\n', parts);
        }
    }

    /// <summary>
    /// Mientras se mueve el cursor la pregunta se reconoce por su texto, no por <see cref="QuestionIndex"/>: la pestaña
    /// actual se deduce de las ✔ y una casilla marcada puede cambiarlas. Claude Code no repite el texto de una pregunta.
    /// </summary>
    public bool IsSameQuestion(AgentAskDialog other) {
        return Review == other.Review && QuestionCount == other.QuestionCount && string.Equals(AgentAskReader.Collapse(Question), AgentAskReader.Collapse(other.Question), StringComparison.Ordinal);
    }
}

/// <summary>
/// Lee el diálogo de AskUserQuestion de Claude Code en la pantalla: el encabezado («Ask · Color» con una pregunta,
/// «Ask  Color ✔   Frutas   Submit» con varias; en versiones anteriores, la barra ☐ Color ☐ Frutas ✔ Submit), la
/// pregunta, las opciones numeradas con su descripción, las casillas de la selección múltiple con su «Submit» o «Next»,
/// la opción para escribir y la pestaña de revisión. Lo que viene después de la línea que cierra las opciones («Chat
/// about this») y el pie de teclas no son opciones.
/// <para>
/// El encabezado tiene que estar justo bajo el marco del diálogo (la barra antigua también vale si trae las flechas o
/// «Submit»), y entre él y las opciones no puede haber otro marco: así una lista de tareas (☐ …) sobre un permiso normal
/// no se toma por una pregunta.
/// </para>
/// <para>
/// Con el encabezado «Ask» la última opción siempre es el campo para escribir, aunque ya muestre lo escrito en vez de
/// «Type something else». La pestaña actual solo se distingue por el color: se toma la primera sin ✔, salvo en una
/// selección múltiple con algo marcado, cuya pestaña ya lleva ✔: entonces es la última con ✔ antes de la primera sin él.
/// </para>
/// </summary>
internal static partial class AgentAskReader {

    private const int ScanLines = 40;
    private const int MaxQuestionLines = 8;
    private const string ReviewTitle = "Review your answers";
    private const string SubmitAnswersOption = "Submit answers";
    private const string CancelOption = "Cancel";
    private const string SubmitTab = "Submit";

    public static AgentAskDialog? Read(string screen) {
        var lines = screen.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(Clean).ToList();
        var scanStart = Math.Max(0, lines.Count - ScanLines);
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

        var review = region.Any(l => l.Contains(ReviewTitle, StringComparison.OrdinalIgnoreCase)) || (askHeader.Success && questionCount > 1 && IsReviewChoice(options));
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

        var (question, summary) = review ? SplitReview(heading) : (string.Join('\n', heading.TakeLast(MaxQuestionLines)), string.Empty);
        var answeredRun = firstOpen >= 0 ? firstOpen : tabs.Count;
        var questionIndex = review ? questionCount
            : askHeader.Success && multiSelect && answeredRun > 0 && options.Any(o => o.Checked == true) ? answeredRun
            : firstOpen >= 0 ? firstOpen + 1 : 1;
        return new AgentAskDialog(question, options, multiSelect, questionIndex, questionCount, review, summary, cursor, cursorOnSubmit, multiSelect && goesNext);
    }

    internal static string Collapse(string text) {
        return WhitespacePattern().Replace(text, " ").Trim();
    }

    /// <summary>
    /// La pestaña de revisión: lo que hay entre su título y la pregunta final («Ready to submit…?») es el resumen. Sin
    /// título (la versión actual) no hay pregunta final: todo es resumen, aunque una respuesta termine en «?».
    /// </summary>
    private static (string Question, string Summary) SplitReview(List<string> heading) {
        var body = heading.Where(l => !l.Contains(ReviewTitle, StringComparison.OrdinalIgnoreCase)).ToList();
        var titled = body.Count < heading.Count;
        var question = titled && body.Count > 0 && body[^1].EndsWith('?') ? body[^1] : ReviewTitle;
        var summary = question == ReviewTitle ? body : body.Take(body.Count - 1).ToList();
        return (question, string.Join('\n', summary.TakeLast(MaxQuestionLines * 2).Select(Collapse)));
    }

    private static List<(string Label, bool Answered)> AskTabs(Match header) {
        if(header.Groups["single"].Success) {
            return [(header.Groups["single"].Value.Trim(), false)];
        }

        return TabGapPattern().Split(header.Groups["tabs"].Value.Trim())
            .Where(t => t.Length > 0 && !t.Equals(SubmitTab, StringComparison.OrdinalIgnoreCase))
            .Select(t => (t.TrimEnd('✔').Trim(), t.EndsWith('✔')))
            .ToList();
    }

    private static List<(string Label, bool Answered)> LegacyTabs(string bar) {
        return TabPattern().Matches(bar)
            .Select(m => (Mark: m.Groups["mark"].Value, Label: m.Groups["label"].Value.Trim()))
            .Where(t => !(t.Mark == "✔" && t.Label.Equals(SubmitTab, StringComparison.OrdinalIgnoreCase)))
            .Select(t => (t.Label, t.Mark != "☐"))
            .ToList();
    }

    private static bool IsReviewChoice(List<AgentAskOption> options) {
        return options.Count == 2
            && options[0].Label.Equals(SubmitAnswersOption, StringComparison.OrdinalIgnoreCase)
            && options[1].Label.Equals(CancelOption, StringComparison.OrdinalIgnoreCase);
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
