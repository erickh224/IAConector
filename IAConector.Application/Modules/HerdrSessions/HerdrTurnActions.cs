using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Documents;
using IAConector.Application.Modules.SessionTopics;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed partial class HerdrTurnActions : IHerdrTurnActions {

    public const int MaxListedSteps = 150;
    public const int MaxTitleChars = 80;
    public const int MaxFileNameChars = 60;
    public const string NoBrowserReply = "⚠️ Para armar el PDF necesito Microsoft Edge o Google Chrome en este equipo. Instala uno o indica la ruta completa en Pdf:BrowserPath.";

    public const string BusyPdfAck = "Estoy armando otro PDF; vuelve a apretarlo cuando llegue.";

    private const string _pdfMimeType = "application/pdf";
    private const int _maxCaptionChars = 1024;

    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IHerdrNotificationRouter _router;
    private readonly IMarkdownPdfRenderer _pdf;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTurnActions> _logger;
    private readonly Lock _pdfGate = new();
    private string? _pdfInProgress;

    public HerdrTurnActions(
        ClaudeTranscriptLocator transcripts,
        IEnumerable<IChatOutboundClient> outboundClients,
        IHerdrNotificationRouter router,
        IMarkdownPdfRenderer pdf,
        TimeProvider timeProvider,
        ILogger<HerdrTurnActions> logger) {
        _transcripts = transcripts;
        _outboundClients = outboundClients;
        _router = router;
        _pdf = pdf;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<string> HandleButtonAsync(HerdrTurnPress press, CancellationToken cancellationToken = default) {
        if(HerdrTurnButtons.Parse(press.CallbackData) is not { } reference) {
            return "Botón inválido.";
        }

        if(!_router.IsOwner(press.Channel, press.FromUserId)) {
            return "Solo el owner puede ver los pasos o el PDF de un turno.";
        }

        var file = FindTranscript(reference);
        if(file == null) {
            await ReplyAsync(press, "⚠️ Ya no encuentro el transcript de ese turno: puede que lo hayan borrado o movido.", cancellationToken);
            return "No encontré el turno.";
        }

        return reference.Action switch {
            HerdrTurnButtons.StepsAction => await SendStepsAsync(press, file, reference, cancellationToken),
            HerdrTurnButtons.PdfAction => await SendPdfAsync(press, file, reference, cancellationToken),
            _ => "Botón inválido."
        };
    }

    private async Task<string> SendPdfAsync(HerdrTurnPress press, string file, HerdrTurnReference reference, CancellationToken cancellationToken) {
        if(!_pdf.IsAvailable) {
            await ReplyAsync(press, NoBrowserReply, cancellationToken);
            return "No hay navegador para armar el PDF.";
        }

        var key = $"{press.ConversationId}|{press.CallbackData}";
        lock(_pdfGate) {
            if(_pdfInProgress != null) {
                return _pdfInProgress == key ? "Ya lo estoy armando…" : BusyPdfAck;
            }

            _pdfInProgress = key;
        }

        try {
            var turn = ReadTurn(file, reference);
            if(turn == null) {
                await ReplyAsync(press, "Ese turno no tiene una respuesta que pasar a PDF.", cancellationToken);
                return "Sin respuesta.";
            }

            var title = PdfTitle(turn);
            var content = await _pdf.RenderAsync(new MarkdownPdfRequest(turn.Answer, title, PdfSubtitle(turn)), cancellationToken);
            return await SendDocumentAsync(press, title, content, cancellationToken) ? "Listo." : "No pude mandar el PDF.";
        } catch(PdfRenderingException ex) {
            _logger.LogWarning("No pude armar el PDF de un turno: {Error}", ex.Message);
            await ReplyAsync(press, $"⚠️ No pude armar el PDF: {ex.Message}", cancellationToken);
            return "No pude armar el PDF.";
        } finally {
            lock(_pdfGate) {
                _pdfInProgress = null;
            }
        }
    }

    private ClaudeTranscriptTurn? ReadTurn(string file, HerdrTurnReference reference) {
        try {
            return ClaudeTranscript.ReadTurnsAfter(file, reference.From, reference.To).Turns.FirstOrDefault(t => t.Answer.Length > 0);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No pude leer el turno de {File}: {Error}", file, ex.Message);
            return null;
        }
    }

    internal static string PdfTitle(ClaudeTranscriptTurn turn) {
        var heading = FirstHeading(turn.Answer);
        var title = heading != null ? heading.Replace("*", string.Empty).Replace("`", string.Empty).Replace("_", " ") : turn.Prompt ?? string.Empty;
        title = WhiteSpace().Replace(title, " ").Trim();
        if(title.Length == 0) {
            return "Respuesta de Claude Code";
        }

        return title.Length <= MaxTitleChars ? title : title[..(MaxTitleChars - 1)].TrimEnd() + "…";
    }

    private static string? FirstHeading(string markdown) {
        string? fence = null;
        foreach(var line in markdown.Split('\n')) {
            var trimmed = line.Trim();
            if(fence != null) {
                if(trimmed.Length >= fence.Length && trimmed.All(c => c == fence[0])) {
                    fence = null;
                }

                continue;
            }

            if(line.Length - line.TrimStart().Length <= 3 && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))) {
                fence = new string(trimmed[0], trimmed.TakeWhile(c => c == trimmed[0]).Count());
                continue;
            }

            if(HeadingLine().Match(line.TrimEnd('\r')) is { Success: true } heading) {
                return heading.Groups["text"].Value;
            }
        }

        return null;
    }

    internal static string PdfFileName(string title) {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var name = new string(title.Select(c => invalid.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray());
        name = WhiteSpace().Replace(name, " ").Trim().Trim('.');
        if(name.Length > MaxFileNameChars) {
            name = name[..MaxFileNameChars].TrimEnd();
        }

        return (name.Length > 0 ? name : "respuesta") + ".pdf";
    }

    private string PdfSubtitle(ClaudeTranscriptTurn turn) {
        var at = TimeZoneInfo.ConvertTime(turn.EndedAt ?? _timeProvider.GetUtcNow(), _timeProvider.LocalTimeZone);
        return $"Claude Code · {at.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}";
    }

    private async Task<bool> SendDocumentAsync(HerdrTurnPress press, string title, byte[] content, CancellationToken cancellationToken) {
        var client = _outboundClients.FirstOrDefault(c => c.Channel == press.Channel);
        if(client == null) {
            return false;
        }

        try {
            await client.SendDocumentAsync(new OutboundChatDocument {
                Channel = press.Channel,
                ConversationId = press.ConversationId,
                ReplyToMessageId = press.MessageId,
                FileName = PdfFileName(title),
                Caption = title.Length <= _maxCaptionChars ? title : title[.._maxCaptionChars],
                Content = content,
                MimeType = _pdfMimeType
            }, cancellationToken);
            return true;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No pude mandar el PDF de un turno a {Conversation}: {Error}", press.ConversationId, ex.Message);
            return false;
        }
    }

    private string? FindTranscript(HerdrTurnReference reference) {
        try {
            var file = _transcripts.Find(reference.TranscriptId.ToString("D"));
            return file != null && ClaudeTranscript.Size(file) >= reference.To ? file : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No pude buscar el transcript {Id}: {Error}", reference.TranscriptId, ex.Message);
            return null;
        }
    }

    private async Task<string> SendStepsAsync(HerdrTurnPress press, string file, HerdrTurnReference reference, CancellationToken cancellationToken) {
        IReadOnlyList<ClaudeToolStep> steps;
        try {
            steps = ClaudeTranscript.ReadSteps(file, reference.From, reference.To);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No pude leer los pasos de {File}: {Error}", file, ex.Message);
            return "No pude leer el transcript.";
        }

        return await ReplyAsync(press, FormatSteps(steps), cancellationToken) ? "Listo." : "No pude mandar los pasos.";
    }

    internal static string FormatSteps(IReadOnlyList<ClaudeToolStep> steps) {
        if(steps.Count == 0) {
            return "🔍 Este turno no usó herramientas.";
        }

        var lines = new List<string>();
        var shown = 0;
        while(shown < steps.Count && lines.Count < MaxListedSteps) {
            var repeats = 1;
            while(shown + repeats < steps.Count && steps[shown + repeats] == steps[shown]) {
                repeats++;
            }

            lines.Add(StepLine(steps[shown], repeats));
            shown += repeats;
        }

        var text = new StringBuilder($"🔍 {steps.Count} {(steps.Count == 1 ? "paso" : "pasos")}\n\n");
        text.AppendJoin('\n', lines);
        if(shown < steps.Count) {
            text.Append($"\n… y {steps.Count - shown} más");
        }

        return text.ToString();
    }

    private static string StepLine(ClaudeToolStep step, int repeats) {
        var line = new StringBuilder($"{step.Icon} {step.Tool}");
        if(step.Argument.Length > 0) {
            line.Append($": `{step.ShortArgument().Replace('`', '\'')}`");
        }

        if(repeats > 1) {
            line.Append($" ×{repeats}");
        }

        return line.ToString();
    }

    [GeneratedRegex(@"^ {0,3}#{1,3}[ \t]+(?<text>.+?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WhiteSpace();

    private async Task<bool> ReplyAsync(HerdrTurnPress press, string text, CancellationToken cancellationToken) {
        var client = _outboundClients.FirstOrDefault(c => c.Channel == press.Channel);
        if(client == null) {
            return false;
        }

        try {
            await client.SendTextAsync(new OutboundChatMessage {
                Channel = press.Channel,
                ConversationId = press.ConversationId,
                ReplyToMessageId = press.MessageId,
                Text = text,
                Silent = true
            }, cancellationToken);
            return true;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No pude responder el botón de un turno en {Conversation}: {Error}", press.ConversationId, ex.Message);
            return false;
        }
    }
}
