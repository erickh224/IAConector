using System.Security.Cryptography;
using System.Text;
using IAConector.Infra.WhatsApp.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.WhatsApp;

internal static class WhatsAppSignatureValidator {

    /// <summary>Sin <c>AppSecret</c> no hay cómo saber que el webhook viene de Meta: se rechaza.</summary>

    public static bool IsValid(string rawBody, IReadOnlyDictionary<string, string> headers, WhatsAppOptions options) {
        if(string.IsNullOrWhiteSpace(options.AppSecret)) {
            return false;
        }

        if(!headers.TryGetValue("X-Hub-Signature-256", out var signatureHeader) || string.IsNullOrWhiteSpace(signatureHeader)) {
            return false;
        }

        var expectedPrefix = "sha256=";
        if(!signatureHeader.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var receivedHash = signatureHeader[expectedPrefix.Length..];
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(options.AppSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody));
        var computed = Convert.ToHexString(hash).ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computed),
            Encoding.UTF8.GetBytes(receivedHash.ToLowerInvariant()));
    }
}
