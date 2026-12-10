using System.Security.Cryptography;
using System.Text;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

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
        if(!_options.Enabled) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Telegram connector is disabled."
            });
        }

        if(_options.UsePolling) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Telegram webhook is disabled while UsePolling=true."
            });
        }

        if(string.IsNullOrWhiteSpace(_options.WebhookSecretToken)) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Telegram webhook requires Telegram:WebhookSecretToken."
            });
        }

        request.Headers.TryGetValue(SecretTokenHeaderName, out var secret);
        if(!SecretMatches(secret, _options.WebhookSecretToken)) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Invalid Telegram webhook secret token."
            });
        }

        var messages = TelegramUpdateParser.ParseWebhookBody(request.RawBody, _options, _forumOptions);
        return Task.FromResult(new InboundWebhookResult {
            Messages = messages
        });
    }

    private static bool SecretMatches(string? received, string expected) {
        if(string.IsNullOrEmpty(received)) {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received), Encoding.UTF8.GetBytes(expected));
    }
}
