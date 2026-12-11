using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram.Options;

/// <summary>Con Telegram por webhook, sin WebhookSecretToken cualquiera podría mandarle updates al bot: no arranca.</summary>
public sealed class TelegramOptionsValidator : IValidateOptions<TelegramOptions> {

    public ValidateOptionsResult Validate(string? name, TelegramOptions options) {
        if(options.Enabled && !options.UsePolling && string.IsNullOrWhiteSpace(options.WebhookSecretToken)) {
            return ValidateOptionsResult.Fail(
                "Telegram:WebhookSecretToken es obligatorio con Telegram:UsePolling en false: sin él cualquiera podría mandarle updates falsos al webhook. "
                + "Ponle un valor largo y aleatorio (y pásalo como secret_token en setWebhook) o usa UsePolling: true.");
        }

        return ValidateOptionsResult.Success;
    }
}
