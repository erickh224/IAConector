using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public enum TelegramWebhookOutcome {
    Accepted,
    Rejected,
    Malformed
}

public sealed class TelegramInboundAdapter : IChatInboundAdapter {

    public const string SecretTokenHeaderName = "X-Telegram-Bot-Api-Secret-Token";

    private readonly TelegramOptions _options;
    private readonly TelegramForumOptions _forumOptions;

    public TelegramInboundAdapter(IOptions<TelegramOptions> options, IOptions<TelegramForumOptions> forumOptions) {
        _options = options.Value;
        _forumOptions = forumOptions.Value;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public Task<InboundWebhookResult> ParseWebhookAsync(InboundWebhookRequest request, CancellationToken cancellationToken = default) {
        var rejection = Reject(request);
        if(rejection != null) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = rejection
            });
        }

        IReadOnlyList<InboundChatMessage> messages;
        try {
            messages = TelegramUpdateParser.ParseWebhookBody(request.RawBody, _options, _forumOptions);
        } catch(Exception ex) when(IsMalformed(ex)) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Malformed Telegram update."
            });
        }

        return Task.FromResult(new InboundWebhookResult {
            Messages = messages
        });
    }

    public async Task<TelegramWebhookOutcome> DispatchWebhookAsync(InboundWebhookRequest request, ITelegramUpdateSink sink, CancellationToken cancellationToken = default) {
        if(Reject(request) != null) {
            return TelegramWebhookOutcome.Rejected;
        }

        TelegramCallbackQuery? callback;
        InboundChatMessage? message;
        IAConector.Abstractions.Pairing.TelegramPairingSignal? pairing;
        try {
            using var document = JsonDocument.Parse(request.RawBody);
            var update = document.RootElement;
            if(update.ValueKind != JsonValueKind.Object) {
                return TelegramWebhookOutcome.Malformed;
            }

            pairing = TelegramPairingUpdateReader.TryRead(update, _options.BotUsername);
            callback = TelegramUpdateParser.TryParseCallbackQuery(update);
            message = callback == null ? TelegramUpdateParser.TryParseUpdate(update, _options, _forumOptions) : null;
        } catch(Exception ex) when(IsMalformed(ex)) {
            return TelegramWebhookOutcome.Malformed;
        }

        if(pairing != null && await sink.OnPairingSignalAsync(pairing, cancellationToken)) {
            return TelegramWebhookOutcome.Accepted;
        }

        if(callback != null) {
            await sink.OnCallbackAsync(callback, cancellationToken);
        } else if(message != null) {
            await sink.OnMessageAsync(message, cancellationToken);
        }

        return TelegramWebhookOutcome.Accepted;
    }

    private static bool IsMalformed(Exception ex) {
        return ex is JsonException or InvalidOperationException or ArgumentException or FormatException;
    }

    private string? Reject(InboundWebhookRequest request) {
        if(!_options.Enabled) {
            return "Telegram connector is disabled.";
        }

        if(_options.UsePolling) {
            return "Telegram webhook is disabled while UsePolling=true.";
        }

        if(string.IsNullOrWhiteSpace(_options.WebhookSecretToken)) {
            return "Telegram webhook requires Telegram:WebhookSecretToken.";
        }

        request.Headers.TryGetValue(SecretTokenHeaderName, out var secret);
        return SecretMatches(secret, _options.WebhookSecretToken) ? null : "Invalid Telegram webhook secret token.";
    }

    private static bool SecretMatches(string? received, string expected) {
        if(string.IsNullOrEmpty(received)) {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received), Encoding.UTF8.GetBytes(expected));
    }
}
