using System.Security.Cryptography;
using System.Text;

namespace Core.Communication;

public static class CommunicationWebhookSecurity
{
    public static bool VerifyMetaSignature(ReadOnlySpan<byte> rawBody, string? signatureHeader, string appSecret)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(appSecret) || !signatureHeader.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) return false;
        var supplied = signatureHeader[7..];
        if (supplied.Length != 64) return false;
        Span<byte> expected = stackalloc byte[32]; using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret)); hmac.TryComputeHash(rawBody, expected, out _);
        try { var provided = Convert.FromHexString(supplied); return provided.Length == 32 && CryptographicOperations.FixedTimeEquals(expected, provided); } catch (FormatException) { return false; }
    }

    public static bool VerifyTwilioSignature(string requestUrl, IReadOnlyDictionary<string, string> formValues, string? signatureHeader, string authToken)
    {
        if (string.IsNullOrWhiteSpace(requestUrl) || string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(authToken)) return false;
        var canonical = new StringBuilder(requestUrl);
        foreach (var pair in formValues.OrderBy(pair => pair.Key, StringComparer.Ordinal)) canonical.Append(pair.Key).Append(pair.Value);
#pragma warning disable CA5350 // Twilio's documented webhook signature protocol is HMAC-SHA1.
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(authToken));
#pragma warning restore CA5350
        var expected = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString())));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signatureHeader));
    }
}
