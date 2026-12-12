using System.Text;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.SessionTopics;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrTurnActions : IHerdrTurnActions {

    public const int MaxListedSteps = 150;

    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IHerdrNotificationRouter _router;
    private readonly ILogger<HerdrTurnActions> _logger;

    public HerdrTurnActions(ClaudeTranscriptLocator transcripts, IEnumerable<IChatOutboundClient> outboundClients, IHerdrNotificationRouter router, ILogger<HerdrTurnActions> logger) {
        _transcripts = transcripts;
        _outboundClients = outboundClients;
        _router = router;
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
            _ => "Botón inválido."
        };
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
