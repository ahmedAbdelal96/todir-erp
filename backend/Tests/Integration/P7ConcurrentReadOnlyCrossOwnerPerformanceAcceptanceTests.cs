using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class P7ConcurrentReadOnlyCrossOwnerPerformanceAcceptanceTests
{
    private static readonly JsonSerializerOptions EvidenceJsonOptions = new() { WriteIndented = true };

    [Fact(DisplayName = "P7 authenticated concurrent cross-owner reads report latency, throughput, errors and runtime sample")]
    [Trait("Category", "Performance")]
    public async Task AuthenticatedCrossOwnerReadWorkloadWritesPerformanceEvidence()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString), "TODIR_DATABASE_CONNECTION must target the canonical local Development database.");
        var runtimeTarget = new NpgsqlConnectionStringBuilder(connectionString!);
        Assert.Equal("todir", runtimeTarget.Database);
        Assert.Equal("127.0.0.1", runtimeTarget.Host);
        Assert.Equal(15432, runtimeTarget.Port);
        var password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD");
        Assert.False(string.IsNullOrWhiteSpace(password), "SEED_DEFAULT_PASSWORD is required; the test does not use a password fallback.");
        var apiBaseUrl = Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_API_URL") ?? "http://127.0.0.1:5080";
        var apiProcessIdText = Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_API_PROCESS_ID");
        Assert.True(int.TryParse(apiProcessIdText, out var apiProcessId) && apiProcessId > 0, "TODIR_ACCEPTANCE_API_PROCESS_ID must identify the verified existing Development API process.");
        // This is the verified Atlas MAIN Development entity used by the canonical P7 fixtures.
        var entityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var owners = new[]
        {
            new OwnerEndpoint("admin@atlas.com", $"/api/v1/purchasing/legal-entities/{entityId:D}/purchase-orders/management-summary", "purchasing"),
            new OwnerEndpoint("sales@atlas.com", $"/api/v1/sales/legal-entities/{entityId:D}/orders?page=1&pageSize=20", "sales"),
            new OwnerEndpoint("support-manager@atlas.com", $"/api/v1/support/work/mine?legalEntityId={entityId:D}&pageSize=20", "support"),
            new OwnerEndpoint("inventory-approver@atlas.com", $"/api/v1/inventory/legal-entities/{entityId:D}/balances/summary", "inventory"),
            new OwnerEndpoint("accountant@atlas.com", $"/api/v1/accounting/legal-entities/{entityId:D}/trial-balance?from=2000-01-01&to={today}", "accounting")
        };
        const int requestsPerPath = 50;
        var clients = new List<HttpClient>(owners.Length);
        using var readinessClient = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };
        using var readinessResponse = await readinessClient.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, readinessResponse.StatusCode);
        foreach (var owner in owners)
        {
            var ownerClient = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(apiBaseUrl) };
            await LoginAsync(ownerClient, owner.Email, password!);
            clients.Add(ownerClient);
        }
        var samples = new List<Sample>(owners.Length * requestsPerPath);
        using var process = Process.GetProcessById(apiProcessId);
        var cpuStart = process.TotalProcessorTime;
        var rssStart = process.WorkingSet64;
        var clock = Stopwatch.StartNew();
        var gate = new object();
        const int concurrentRequestsPerOwnerPerWave = 5;
        for (var wave = 0; wave < requestsPerPath / concurrentRequestsPerOwnerPerWave; wave++)
        {
            await Task.WhenAll(owners.SelectMany((owner, ownerIndex) => Enumerable.Range(0, concurrentRequestsPerOwnerPerWave).Select(async _ =>
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    using var response = await clients[ownerIndex].GetAsync(owner.Path);
                    timer.Stop();
                    var commandCount = response.Headers.TryGetValues("X-Todir-Db-Commands", out var values)
                        && int.TryParse(values.FirstOrDefault(), out var parsed) ? parsed : (int?)null;
                    lock (gate) samples.Add(new Sample(owner.Owner, owner.Path, timer.Elapsed.TotalMilliseconds, (int)response.StatusCode, commandCount));
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
                {
                    timer.Stop();
                    lock (gate) samples.Add(new Sample(owner.Owner, owner.Path, timer.Elapsed.TotalMilliseconds, 0, null));
                }
            })));
        }
        clock.Stop();
        process.Refresh();

        var sorted = samples.Select(sample => sample.Milliseconds).Order().ToArray();
        var successes = samples.Count(sample => sample.StatusCode is >= 200 and < 300);
        var errors = samples.Count - successes;
        var perEndpoint = samples.GroupBy(sample => sample.Owner).Select(group =>
        {
            var endpointLatencies = group.Select(sample => sample.Milliseconds).Order().ToArray();
            var endpointSuccesses = group.Count(sample => sample.StatusCode is >= 200 and < 300);
            return new
            {
                owner = group.Key,
                endpoint = group.First().Path,
                requestCount = group.Count(),
                successCount = endpointSuccesses,
                errorCount = group.Count() - endpointSuccesses,
                latencyMilliseconds = new { p50 = Percentile(endpointLatencies, .50), p95 = Percentile(endpointLatencies, .95), p99 = Percentile(endpointLatencies, .99) }
            };
        }).ToArray();
        var evidence = new
        {
            scenario = "authenticated-read-only-cross-owner-development",
            tenant = "atlas-trading",
            legalEntityId = entityId,
            concurrency = owners.Length * concurrentRequestsPerOwnerPerWave,
            waves = requestsPerPath / concurrentRequestsPerOwnerPerWave,
            distinctAuthenticatedUsers = owners.Select(owner => owner.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            endpoints = owners.Select(owner => new { owner.Owner, owner.Path }).ToArray(),
            totalRequests = samples.Count,
            successfulRequests = successes,
            errorCount = errors,
            perEndpoint,
            durationMilliseconds = clock.Elapsed.TotalMilliseconds,
            throughputRequestsPerSecond = samples.Count / clock.Elapsed.TotalSeconds,
            latencyMilliseconds = new { p50 = Percentile(sorted, .50), p95 = Percentile(sorted, .95), p99 = Percentile(sorted, .99) },
            databaseCommandCounts = new
            {
                observed = samples.Count(sample => sample.DbCommands.HasValue),
                meanWhenPresent = samples.Where(sample => sample.DbCommands.HasValue).Select(sample => sample.DbCommands!.Value).DefaultIfEmpty().Average()
            },
            processSample = new
            {
                available = true,
                scope = "verified existing local Development API process",
                processId = apiProcessId,
                cpuMilliseconds = (process.TotalProcessorTime - cpuStart).TotalMilliseconds,
                rssStartBytes = rssStart,
                rssEndBytes = process.WorkingSet64
            },
        };
        var outputDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../artifacts/performance/eoe-p7"));
        Directory.CreateDirectory(outputDirectory);
        await File.WriteAllTextAsync(Path.Combine(outputDirectory, $"cross-owner-read-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmssfff}.json"), JsonSerializer.Serialize(evidence, EvidenceJsonOptions));

        Assert.Equal(owners.Length * requestsPerPath, samples.Count);
        Assert.Equal(samples.Count, successes);
        Assert.Equal(owners.Length, owners.Select(owner => owner.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var authentication = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Authenticated", authentication.GetProperty("state").GetString());
        var session = await client.GetFromJsonAsync<JsonElement>("/api/v1/session");
        Assert.True(session.GetProperty("authenticated").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(session.GetProperty("tenantId").GetString()));
    }

    private static double Percentile(double[] values, double percentile)
        => values.Length == 0 ? 0 : values[Math.Clamp((int)Math.Ceiling(percentile * values.Length) - 1, 0, values.Length - 1)];

    private sealed record OwnerEndpoint(string Email, string Path, string Owner);
    private sealed record Sample(string Owner, string Path, double Milliseconds, int StatusCode, int? DbCommands);
}
