using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.SessionTopics;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Preguntas de AskUserQuestion con botones: una opción responde (y la pregunta siguiente llega enseguida), una casilla
/// se marca en la terminal y el mensaje se edita con lo que quedó marcado, «Enviar» lleva el cursor a «Submit», y la
/// revisión final se envía con «Enviar respuestas». «Otro…» pide el texto: el siguiente mensaje de quien lo tocó en esa
/// conversación, antes de <see cref="TypedAnswerWindow"/>, se escribe en el campo de la opción. Antes de cada secuencia
/// de teclas se relee la pantalla y, si la pregunta cambió, no se envía nada y se manda la nueva.
/// </summary>
internal sealed partial class HerdrDelegationCoordinator {

    private const string AskOtherChoice = "other";
    private const string AskSendChoice = "send";
    private const string AskSubmitChoice = "submit";
    private const string CursorDownKey = "down";
    private const string CursorUpKey = "up";
    private const int MaxFieldLeaveSteps = 2;
    private const int MaxAskCursorSteps = 12;
    private const int AskQuestionPreviewChars = 120;
    private const int TypedPreviewChars = 60;

    private static readonly TimeSpan TypedAnswerWindow = TimeSpan.FromMinutes(5);
    private static readonly HerdrButtonOutcome CursorLostOutcome = new("No pude mover el cursor.", "⚠️ No pude llevar el cursor a esa opción en la terminal: no envié nada. Revísala con /leer.");
    private const string TextFieldLost = "⚠️ No pude confirmar en la terminal el campo para escribir: no envié tu respuesta. Revísala con /leer.";
    private const string TextFieldNotEmpty = "⚠️ El campo para escribir ya tiene texto en la terminal: no escribí el tuyo para no mezclarlos. Revísalo con /leer.";

    private readonly ConcurrentDictionary<TypedAnswerKey, TypedAnswerWait> _typedAnswers = new();

    private static (string Text, Dictionary<string, string> Choices) BuildAskDialog(HerdrSession session, AgentAskDialog ask) {
        var choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var text = new StringBuilder();
        if(ask.Review) {
            text.Append($"📋 {session.DisplayName} (#{session.Number}): revisa tus respuestas antes de enviarlas.");
            if(ask.ReviewSummary.Length > 0) {
                text.Append("\n\n").Append(ask.ReviewSummary);
            }

            choices[AskSubmitChoice] = "✅ Enviar respuestas";
            choices[EscapeChoice] = "✖ Cancelar";
            return (text.ToString(), choices);
        }

        var position = ask.QuestionCount > 1 ? $" ({ask.QuestionIndex} de {ask.QuestionCount})" : string.Empty;
        text.Append($"❓ {session.DisplayName} (#{session.Number}) te pregunta{position}:\n\n");
        text.Append(ask.Question.Length > 0 ? ask.Question : "(sin texto de pregunta)").Append('\n');
        foreach(var option in ask.Options.Where(o => !o.IsFreeText)) {
            text.Append($"\n{option.Number}. {option.Label}");
            if(option.Description.Length > 0) {
                text.Append($" — {option.Description}");
            }

            var key = option.Number.ToString(CultureInfo.InvariantCulture);
            choices[key] = ask.MultiSelect ? $"{CheckMark(option)} {option.Label}" : $"{option.Number}. {option.Label}";
        }

        if(ask.FreeText is { } free) {
            choices[AskOtherChoice] = ask.MultiSelect ? $"{CheckMark(free)} ✍️ Otro…" : "✍️ Otro…";
        }

        if(ask.MultiSelect) {
            text.Append($"\n\nMarca una o varias y toca «{ConfirmName(ask)}».");
            choices[AskSendChoice] = ask.ConfirmGoesNext ? "➡️ Siguiente" : "✅ Enviar";
        }

        choices[EscapeChoice] = "Esc (cancelar)";
        return (text.ToString(), choices);
    }

    private static string ConfirmName(AgentAskDialog ask) {
        return ask.ConfirmGoesNext ? "Siguiente" : "Enviar";
    }

    private static string CheckMark(AgentAskOption option) {
        return option.Checked == true ? "☑" : "☐";
    }

    private async Task<HerdrButtonOutcome> AnswerAskAsync(HerdrDelegation delegation, HerdrSession session, AgentAskDialog ask, string key, string label, HerdrButtonPress press, CancellationToken cancellationToken) {
        try {
            if(key.Equals(AskOtherChoice, StringComparison.OrdinalIgnoreCase)) {
                return await RequestTypedAnswerAsync(delegation, ask, press, cancellationToken);
            }

            if(key.Equals(EscapeChoice, StringComparison.OrdinalIgnoreCase)) {
                await _herdrClient.SendKeysAsync(delegation.PaneId, [EscapeChoice], cancellationToken);
                Resume(delegation);
                return new HerdrButtonOutcome("Enviado.", $"▶️ Cancelé la pregunta en {delegation.SessionName}.");
            }

            if(key.Equals(AskSendChoice, StringComparison.OrdinalIgnoreCase) || key.Equals(AskSubmitChoice, StringComparison.OrdinalIgnoreCase)) {
                var submit = SubmitOption(ask);
                if(!await MoveAskCursorAsync(delegation.PaneId, ask, a => ask.Review ? a.CursorOption == submit : a.CursorOnSubmit, MaxAskCursorSteps, CursorDownKey, cancellationToken)) {
                    return CursorLostOutcome;
                }

                await _herdrClient.SendKeysAsync(delegation.PaneId, [EnterChoice], cancellationToken);
                var done = ask.Review ? $"▶️ Envié tus respuestas a {delegation.SessionName}."
                    : ask.ConfirmGoesNext ? $"▶️ Pasé a la siguiente pregunta en {delegation.SessionName} con lo que marcaste."
                    : $"▶️ Envié lo que marcaste en {delegation.SessionName}.";
                return new HerdrButtonOutcome("Enviado.", await AfterAskAnswerAsync(delegation, session, done, cancellationToken));
            }

            if(ask.MultiSelect) {
                return await ToggleAskOptionAsync(delegation, session, ask, key, cancellationToken);
            }

            if(!await LeaveFreeTextFieldAsync(delegation.PaneId, ask, cancellationToken)) {
                return CursorLostOutcome;
            }

            await _herdrClient.SendKeysAsync(delegation.PaneId, [key], cancellationToken);
            return new HerdrButtonOutcome("Enviado.", await AfterAskAnswerAsync(delegation, session, $"▶️ Respondí «{label}» en {delegation.SessionName}.", cancellationToken));
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude responder la pregunta de {PaneId}: {Error}", delegation.PaneId, ex.Message);
            return HerdrUnavailableOutcome;
        }
    }

    /// <summary>La casilla se marca en la terminal y el mensaje del botón se edita con lo que quedó marcado en ella.</summary>
    private async Task<HerdrButtonOutcome> ToggleAskOptionAsync(HerdrDelegation delegation, HerdrSession session, AgentAskDialog ask, string key, CancellationToken cancellationToken) {
        if(!await LeaveFreeTextFieldAsync(delegation.PaneId, ask, cancellationToken)) {
            return CursorLostOutcome;
        }

        await _herdrClient.SendKeysAsync(delegation.PaneId, [key], cancellationToken);
        await AskStepAsync(cancellationToken);
        var screen = await ReadPermissionScreenAsync(delegation.PaneId, cancellationToken);
        if(AgentAskReader.Read(screen) is not { } after || !string.Equals(after.Signature, delegation.PermissionSignature, StringComparison.Ordinal)) {
            return await PresentPermissionAsync(delegation, session, screen, cancellationToken)
                ? new HerdrButtonOutcome("La pregunta cambió: te mandé la nueva.", "⏱️ La pregunta cambió: responde la nueva.")
                : NotReshownOutcome;
        }

        var (text, choices) = BuildAskDialog(session, after);
        delegation.PermissionChoices = choices;
        var marked = after.Options.FirstOrDefault(o => o.Number.ToString(CultureInfo.InvariantCulture) == key)?.Checked == true;
        return new HerdrButtonOutcome(marked ? "Marcada." : "Desmarcada.", text, Buttons(delegation, choices));
    }

    /// <summary>
    /// Tras responder, la pregunta siguiente (otra pestaña o la revisión) se manda enseguida, sin esperar al ciclo. Si no
    /// hay otra, la delegación vuelve a trabajando como con un permiso.
    /// </summary>
    private async Task<string> AfterAskAnswerAsync(HerdrDelegation delegation, HerdrSession session, string done, CancellationToken cancellationToken) {
        await AskStepAsync(cancellationToken);
        string screen;
        try {
            screen = await ReadPermissionScreenAsync(delegation.PaneId, cancellationToken);
        } catch(InvalidOperationException) {
            screen = string.Empty;
        }

        if(AgentAskReader.Read(screen) is { } next
            && !string.Equals(next.Signature, delegation.PermissionSignature, StringComparison.Ordinal)
            && await PresentPermissionAsync(delegation, session, screen, cancellationToken)) {
            return $"{done} Te mandé la siguiente.";
        }

        Resume(delegation);
        return $"{done} Te aviso cuando termine.";
    }

    private void Resume(HerdrDelegation delegation) {
        delegation.State = HerdrDelegationState.Sent;
        delegation.ResumedAt = _timeProvider.GetUtcNow();
        delegation.PermissionChoices.Clear();
        foreach(var wait in _typedAnswers.Where(w => w.Value.DelegationId == delegation.Id).ToList()) {
            _typedAnswers.TryRemove(wait.Key, out _);
        }
    }

    private async Task<HerdrButtonOutcome> RequestTypedAnswerAsync(HerdrDelegation delegation, AgentAskDialog ask, HerdrButtonPress press, CancellationToken cancellationToken) {
        var to = press.PressedIn ?? new ChatRecipient(delegation.Requester.Channel, delegation.Requester.ConversationId);
        var now = _timeProvider.GetUtcNow();
        foreach(var expired in _typedAnswers.Where(w => w.Value.ExpiresAt <= now).ToList()) {
            _typedAnswers.TryRemove(expired.Key, out _);
        }

        _typedAnswers[new TypedAnswerKey(to.Channel, to.ConversationId, press.UserId)] = new TypedAnswerWait(delegation.Id, delegation.PromptVersion, now + TypedAnswerWindow);
        var question = Shorten(AgentAskReader.Collapse(ask.Question), AskQuestionPreviewChars);
        var text = $"✍️ Escribe tu respuesta a «{question}» y mándala en un mensaje (tienes 5 min).";
        var request = _outboundClients.OfType<IChatTextRequest>().FirstOrDefault(r => r.Channel == to.Channel);
        if(request == null) {
            await NotifyAsync(delegation, new HerdrRequester(to.Channel, to.ConversationId, press.UserId), text, cancellationToken);
        } else {
            try {
                await request.RequestTextAsync(to.ConversationId, text, "Tu respuesta", cancellationToken);
            } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
                _logger.LogWarning("No pude pedir el texto de la respuesta de la delegación {Id}: {Error}", delegation.Id, ex.Message);
            }
        }

        return new HerdrButtonOutcome("Escribe tu respuesta.", null);
    }

    public async Task<string?> AnswerWithTextAsync(ChatChannel channel, string conversationId, string userId, string text, CancellationToken cancellationToken = default) {
        var key = new TypedAnswerKey(channel, conversationId, userId);
        if(_typedAnswers.IsEmpty || !_typedAnswers.TryRemove(key, out var wait) || _timeProvider.GetUtcNow() > wait.ExpiresAt) {
            return null;
        }

        if(Find(wait.DelegationId) is not { } delegation) {
            return null;
        }

        if(!await CanAnswerAsync(delegation.Requester, userId, cancellationToken)) {
            return NotYoursFor(delegation.Requester).Ack;
        }

        string? reply;
        using(await EnterLaneAsync(delegation.Key, cancellationToken)) {
            reply = await TypeAnswerAsync(delegation, key, wait, text.Trim(), cancellationToken);
            _journal.Stage([delegation], IsTracked);
        }

        await SaveFromChatAsync(cancellationToken);
        return reply;
    }

    /// <summary>
    /// Null si la pregunta ya no espera ese texto (se respondió en la terminal, con /k o con otro botón, o llegó otra): el
    /// mensaje sigue su camino normal en vez de perderse.
    /// </summary>
    private async Task<string?> TypeAnswerAsync(HerdrDelegation delegation, TypedAnswerKey key, TypedAnswerWait wait, string text, CancellationToken cancellationToken) {
        if(!IsTracked(delegation) || delegation.State != HerdrDelegationState.Blocked || delegation.PromptVersion != wait.Version) {
            return null;
        }

        if(!text.Any(c => !char.IsControl(c) && !char.IsWhiteSpace(c))) {
            _typedAnswers[key] = wait;
            return "Tu respuesta no tiene texto que se pueda escribir: mándala de nuevo.";
        }

        if(await TryListSessionsForButtonAsync(cancellationToken) is not { } sessions) {
            _typedAnswers[key] = wait;
            return "⚠️ herdr no respondió: manda tu respuesta de nuevo en unos segundos.";
        }

        var session = FindTracked(sessions, delegation);
        if(session is not { Writable: true } || !IsBlocked(session.Agent.Status)) {
            return null;
        }

        Track(delegation, session);
        string screen;
        try {
            screen = await ReadPermissionScreenAsync(delegation.PaneId, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude leer la pantalla de {PaneId} para escribir la respuesta: {Error}", delegation.PaneId, ex.Message);
            _typedAnswers[key] = wait;
            return "⚠️ No pude leer la pantalla: manda tu respuesta de nuevo en unos segundos.";
        }

        if(!string.Equals(AgentTurnReader.PermissionSignature(screen), delegation.PermissionSignature, StringComparison.Ordinal)) {
            return await PresentPermissionAsync(delegation, session, screen, cancellationToken)
                ? "⏱️ La pregunta cambió: te mandé la nueva y no escribí tu texto."
                : "⚠️ La pregunta cambió y no pude mandarte la nueva: no escribí tu texto.";
        }

        if(AgentAskReader.Read(screen) is not { FreeText: { } free } ask) {
            return "Esa pregunta no acepta texto libre: elige una de sus opciones.";
        }

        if(free.HasTypedText) {
            return TextFieldNotEmpty;
        }

        try {
            return ask.MultiSelect
                ? await TypeOtherInChecklistAsync(delegation, session, ask, free, text, cancellationToken)
                : await TypeOtherAnswerAsync(delegation, session, ask, free, text, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("herdr falló mientras escribía la respuesta en {PaneId}: {Error}", delegation.PaneId, ex.Message);
            return "⚠️ herdr no respondió mientras escribía tu respuesta: revísala en la terminal con /leer.";
        }
    }

    /// <summary>
    /// El número de «Otro» lleva el cursor a su campo vacío (con texto ya escrito, lo enviaría tal cual: por eso antes se
    /// comprueba que esté vacío); se escribe ahí y se envía con Enter solo si el cursor sigue en él.
    /// </summary>
    private async Task<string> TypeOtherAnswerAsync(HerdrDelegation delegation, HerdrSession session, AgentAskDialog ask, AgentAskOption free, string text, CancellationToken cancellationToken) {
        if(ask.CursorOption != free.Number) {
            await _herdrClient.SendKeysAsync(delegation.PaneId, [free.Number.ToString(CultureInfo.InvariantCulture)], cancellationToken);
            await AskStepAsync(cancellationToken);
        }
        if(!await MoveAskCursorAsync(delegation.PaneId, ask, a => a.CursorOption == free.Number, MaxAskCursorSteps, CursorDownKey, cancellationToken)) {
            return TextFieldLost;
        }

        await _herdrClient.SendTextAsync(delegation.PaneId, text, cancellationToken);
        await AskStepAsync(cancellationToken);
        if(!await MoveAskCursorAsync(delegation.PaneId, ask, a => a.CursorOption == free.Number, 0, CursorDownKey, cancellationToken)) {
            return TextFieldLost;
        }

        await _herdrClient.SendKeysAsync(delegation.PaneId, [EnterChoice], cancellationToken);
        return await AfterAskAnswerAsync(delegation, session, $"✍️ Respondí «{Shorten(text, TypedPreviewChars)}» en {delegation.SessionName}.", cancellationToken);
    }

    /// <summary>En una selección múltiple, «Otro» se marca, se escribe en su campo y la pregunta vuelve con lo marcado: se envía con «Enviar».</summary>
    private async Task<string> TypeOtherInChecklistAsync(HerdrDelegation delegation, HerdrSession session, AgentAskDialog ask, AgentAskOption free, string text, CancellationToken cancellationToken) {
        if(free.Checked != true && ask.CursorOption != free.Number) {
            await _herdrClient.SendKeysAsync(delegation.PaneId, [free.Number.ToString(CultureInfo.InvariantCulture)], cancellationToken);
            await AskStepAsync(cancellationToken);
        }

        if(!await MoveAskCursorAsync(delegation.PaneId, ask, a => a.CursorOption == free.Number, MaxAskCursorSteps, CursorDownKey, cancellationToken)) {
            return TextFieldLost;
        }

        await _herdrClient.SendTextAsync(delegation.PaneId, text, cancellationToken);
        await AskStepAsync(cancellationToken);
        await PresentPermissionAsync(delegation, session, await ReadPermissionScreenAsync(delegation.PaneId, cancellationToken), cancellationToken);
        return $"✍️ Escribí «{Shorten(text, TypedPreviewChars)}» en «Otro». Revisa lo marcado y toca «{ConfirmName(ask)}».";
    }

    /// <summary>
    /// Con el cursor encima, la fila «Type something» es un campo de texto: un número se escribiría ahí en vez de elegir
    /// la opción. Antes de mandarlo, el cursor sube a la fila anterior.
    /// </summary>
    private async Task<bool> LeaveFreeTextFieldAsync(string paneId, AgentAskDialog ask, CancellationToken cancellationToken) {
        if(ask.FreeText is not { } free || ask.CursorOption != free.Number) {
            return true;
        }

        return await MoveAskCursorAsync(paneId, ask, a => a.FreeText is not { } field || a.CursorOption != field.Number, MaxFieldLeaveSteps, CursorUpKey, cancellationToken);
    }

    /// <summary>
    /// Mueve el cursor con <paramref name="key"/> hasta donde pide <paramref name="reached"/>, releyendo la pantalla antes
    /// de cada tecla. False si la pregunta dejó de verse o no se llegó en <paramref name="maxSteps"/> teclas (con 0 solo
    /// comprueba).
    /// </summary>
    private async Task<bool> MoveAskCursorAsync(string paneId, AgentAskDialog expected, Func<AgentAskDialog, bool> reached, int maxSteps, string key, CancellationToken cancellationToken) {
        for(var step = 0; ; step++) {
            var current = AgentAskReader.Read(await ReadPermissionScreenAsync(paneId, cancellationToken));
            if(current == null || !current.IsSameQuestion(expected)) {
                return false;
            }

            if(reached(current)) {
                return true;
            }

            if(step >= maxSteps) {
                return false;
            }

            await _herdrClient.SendKeysAsync(paneId, [key], cancellationToken);
            await AskStepAsync(cancellationToken);
        }
    }

    private static int SubmitOption(AgentAskDialog ask) {
        return ask.Options.FirstOrDefault(o => o.Label.StartsWith("Submit", StringComparison.OrdinalIgnoreCase))?.Number ?? 1;
    }

    private Task AskStepAsync(CancellationToken cancellationToken) {
        return Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, Options.AskStepMilliseconds)), cancellationToken);
    }

    private readonly record struct TypedAnswerKey(ChatChannel Channel, string ConversationId, string UserId);

    private sealed record TypedAnswerWait(string DelegationId, int Version, DateTimeOffset ExpiresAt);
}
