using Google.Apis.Auth;
using IAConector.Infra.GoogleChat.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public interface IGoogleChatRequestVerifier {
    Task<bool> IsFromGoogleChatAsync(string? authorizationHeader, CancellationToken cancellationToken = default);
}

public sealed class GoogleChatRequestVerifier : IGoogleChatRequestVerifier {

    public const string ChatServiceAccount = "chat@system.gserviceaccount.com";
    private const string _chatCertificatesUrl = "https://www.googleapis.com/service_accounts/v1/jwk/" + ChatServiceAccount;
    private const string _bearerPrefix = "Bearer ";

    private readonly IOptionsMonitor<GoogleChatOptions> _options;
    private readonly ILogger<GoogleChatRequestVerifier> _logger;

    public GoogleChatRequestVerifier(IOptionsMonitor<GoogleChatOptions> options, ILogger<GoogleChatRequestVerifier> logger) {
        _options = options;
        _logger = logger;
    }

    public async Task<bool> IsFromGoogleChatAsync(string? authorizationHeader, CancellationToken cancellationToken = default) {
        var audience = _options.CurrentValue.Audience?.Trim();
        if(string.IsNullOrEmpty(audience)) {
            _logger.LogWarning("Request de Google Chat rechazado: falta GoogleChat:Audience para verificar su firma.");
            return false;
        }

        if(authorizationHeader == null || !authorizationHeader.StartsWith(_bearerPrefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var token = authorizationHeader[_bearerPrefix.Length..].Trim();
        try {
            return IsEndpointUrl(audience)
                ? await IsIdTokenForAsync(token, audience)
                : await IsServiceAccountTokenForAsync(token, audience, cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException) {
            _logger.LogWarning("Request de Google Chat rechazado: {Error}", ex.Message);
            return false;
        }
    }

    public static bool IsEndpointUrl(string audience) {
        return audience.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || audience.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> IsIdTokenForAsync(string token, string audience) {
        var payload = await GoogleJsonWebSignature.ValidateAsync(token, new GoogleJsonWebSignature.ValidationSettings { Audience = [audience] });
        return payload.EmailVerified && string.Equals(payload.Email, ChatServiceAccount, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> IsServiceAccountTokenForAsync(string token, string audience, CancellationToken cancellationToken) {
        var options = new SignedTokenVerificationOptions { CertificatesUrl = _chatCertificatesUrl };
        options.TrustedAudiences.Add(audience);
        options.TrustedIssuers.Add(ChatServiceAccount);
        await JsonWebSignature.VerifySignedTokenAsync(token, options, cancellationToken);
        return true;
    }
}
