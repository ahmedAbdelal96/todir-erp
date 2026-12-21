using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Modules.Compliance.Contracts;

namespace Modules.Compliance.Adapters;

public sealed class EtaOAuthTokenProvider(IHttpClientFactory clients, TimeProvider clock) : IEtaAccessTokenProvider
{
    private readonly object gate = new();
    private readonly Dictionary<string, (string Token, DateTimeOffset ExpiresAt)> tokens = new(StringComparer.Ordinal);

    public async Task<string> GetAccessTokenAsync(EtaProviderCredentials credentials, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.ClientId) || string.IsNullOrWhiteSpace(credentials.ClientSecret))
            throw new ComplianceException("eta.credentials_missing", "ETA system credentials are unavailable.");
        var cacheKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(credentials.ClientId + "\0" + credentials.ClientSecret + "\0" + credentials.Environment)));
        lock (gate)
            if (tokens.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > clock.GetUtcNow().AddMinutes(2)) return cached.Token;

        var identityUrl = credentials.Environment == "Sandbox" ? "https://id.preprod.eta.gov.eg/connect/token" : "https://id.eta.gov.eg/connect/token";
        var client = clients.CreateClient("eta-identity");
        using var request = new HttpRequestMessage(HttpMethod.Post, identityUrl);
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["scope"] = "InvoicingAPI" });
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new ComplianceException("eta.authentication_failed", "ETA taxpayer-system authentication was not accepted.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = json.RootElement;
        var token = root.TryGetProperty("access_token", out var accessToken) ? accessToken.GetString() : null;
        var expires = root.TryGetProperty("expires_in", out var expiresIn) && expiresIn.TryGetInt32(out var seconds) ? seconds : 0;
        if (string.IsNullOrWhiteSpace(token) || expires <= 0) throw new ComplianceException("eta.authentication_response_invalid", "ETA returned an invalid authentication response.");
        lock (gate) tokens[cacheKey] = (token, clock.GetUtcNow().AddSeconds(expires));
        return token;
    }
}
