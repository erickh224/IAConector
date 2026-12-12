using Google.Apis.Auth;
using IAConector.Infra.GoogleChat.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public interface IGoogleChatRequestVerifier {
    /// <summary>True si el header Authorization trae un JWT firmado por Google Chat para esta app.</summary>
    Task<bool> IsFromGoogleChatAsync(string? authorizationHeader, CancellationToken cancellationToken = default);
}

/// <summary>
/// Google Chat firma cada request con un JWT. Con <c>Audience</c> = la URL del endpoint, es un ID token de Google para
/// chat@system.gserviceaccount.com; con <c>Audience</c> = el número del proyecto, lo firma esa cuenta de servicio.
/// Sin <c>Audience</c> no se acepta nada.
/// </summary>
public sealed class GoogleChatRequestVerifier : IGoogleChatRequestVerifier {

    public const string ChatServiceAccount = "chat@system.gserviceaccount.com";
    private const string ChatCertificatesUrl = "https://www.googleapis.com/service_accounts/v1/jwk/" + ChatServiceAccount;
    private const string BearerPrefix = "Bearer ";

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

        if(authorizationHeader == null || !authorizationHeader.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var token = authorizationHeader[BearerPrefix.Length..].Trim();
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
        var options = new SignedTokenVerificationOptions { CertificatesUrl = ChatCertificatesUrl };
        options.TrustedAudiences.Add(audience);
        options.TrustedIssuers.Add(ChatServiceAccount);
        await JsonWebSignature.VerifySignedTokenAsync(token, options, cancellationToken);
        return true;
    }
}
