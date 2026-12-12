using System.Security.Cryptography;
using System.Text;

namespace IAConector.Application.Modules.Pairing;

public static class PairingCodes {

    public const string Prefix = "iac";

    public const int RandomBytes = 24;

    public static readonly int Length = Prefix.Length + (RandomBytes * 4 / 3);

    public static string NewCode() {
        return Prefix + Base64UrlEncode(RandomNumberGenerator.GetBytes(RandomBytes));
    }

    public static string NewId() {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    public static bool LooksLikeCode(string? payload) {
        return payload != null
            && payload.Length == Length
            && payload.StartsWith(Prefix, StringComparison.Ordinal)
            && payload.All(IsDeepLinkCharacter);
    }

    public static byte[] Fingerprint(string code) {
        return SHA256.HashData(Encoding.UTF8.GetBytes(code));
    }

    public static bool Matches(byte[] fingerprint, string candidate) {
        return CryptographicOperations.FixedTimeEquals(fingerprint, Fingerprint(candidate));
    }

    public static bool IsDeepLinkCharacter(char c) {
        return c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-';
    }

    private static string Base64UrlEncode(byte[] bytes) {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
