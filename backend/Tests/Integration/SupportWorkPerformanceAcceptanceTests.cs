using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using NpgsqlTypes;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class SupportWorkPerformanceAcceptanceTests : DatabaseIntegrationTestBase
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new() { WriteIndented = true };
    [Fact(Timeout = 900_000)]
    public async Task Authenticated500CaseWorkloadMeasuresOwnerAndUnreadReads()
    {
        const int workload = 500, samples = 50;
        var admin = Required("TODIR_P04_ADMIN_CONNECTION");
        var runtime = Required("TODIR_DATABASE_CONNECTION");
        var facts = await ReadSeedAsync(admin);
        var rabbitHost = Required("TODIR_RABBITMQ_HOST");
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? Directory.GetCurrentDirectory());
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("Repository root was not found.");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtime).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var ownerClients = facts.Owners.Select(owner => (owner.IdentityId, Client: factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true }))).ToArray();
        var worker = StartWorker(repository.FullName, runtime, rabbitHost);
        var caseIds = new List<Guid>(workload);
        var createTimings = new List<double>(workload);
        var assignTimings = new List<double>(workload);
        var createCommandCounts = new List<int>(workload);
        var assignCommandCounts = new List<int>(workload);
        var writeErrors = 0;
        try
        {
            await LoginAsync(client);
            var csrfToken = await ReadCsrfTokenAsync(client);
            foreach (var owner in ownerClients)
            {
                var email = facts.Owners.Single(x => x.IdentityId == owner.IdentityId).Email;
                await LoginAsync(owner.Client, email);
            }
            for (var i = 0; i < workload; i++)
            {
                var writeWatch = Stopwatch.StartNew();
                using var response = await SendWithTokenAsync(client, HttpMethod.Post, "/api/v1/support/cases", new
                {
                    LegalEntityId = facts.EntityId, CustomerPartyId = (Guid?)facts.PartyId,
                    RequesterContactId = (Guid?)null, Subject = $"Performance acceptance {Guid.NewGuid():N}",
                    Description = "Representative owner API workload.", Channel = "Manual", Priority = "Normal", Severity = "Normal"
                }, csrfToken, $"support-perf-{Guid.NewGuid():N}");
                writeWatch.Stop(); createTimings.Add(writeWatch.Elapsed.TotalMilliseconds);
                if (ReadCommandCount(response) is { } createCommands) createCommandCounts.Add(createCommands);
                if (response.StatusCode != HttpStatusCode.Created) writeErrors++;
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                var json = await response.Content.ReadFromJsonAsync<JsonElement>();
                caseIds.Add(json.GetProperty("case").GetProperty("id").GetGuid());
            }
            // Each active seeded Support role owns a disjoint share of the 500-case workload.
            var ownerAssignment = new Dictionary<Guid, List<Guid>>();
            for (var i = 0; i < caseIds.Count; i++)
            {
                var id = caseIds[i]; var owner = ownerClients[i % ownerClients.Length];
                if (!ownerAssignment.TryGetValue(owner.IdentityId, out var assignedIds)) ownerAssignment[owner.IdentityId] = assignedIds = [];
                assignedIds.Add(id);
                var writeWatch = Stopwatch.StartNew();
                using var response = await SendWithTokenAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{id:D}/assignment",
                    new { AgentId = owner.IdentityId, Reason = "500 item multi-owner performance acceptance" }, csrfToken, null);
                writeWatch.Stop(); assignTimings.Add(writeWatch.Elapsed.TotalMilliseconds);
                if (ReadCommandCount(response) is { } assignCommands) assignCommandCounts.Add(assignCommands);
                if (response.StatusCode != HttpStatusCode.OK) writeErrors++;
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            var ownerMeasures = new List<object>();
            var totalDeliveryReady = await EventuallyAsync(async () =>
            {
                foreach (var owner in ownerClients)
                {
                    using var r = await owner.Client.GetAsync($"/api/v1/notifications?legalEntityId={facts.EntityId:D}&pageSize=50&unreadOnly=true");
                    if (r.StatusCode != HttpStatusCode.OK) return false;
                    var j = await r.Content.ReadFromJsonAsync<JsonElement>();
                    if (!j.TryGetProperty("unreadCount", out var count) || count.GetInt64() < ownerAssignment[owner.IdentityId].Count) return false;
                }
                return true;
            }, TimeSpan.FromMinutes(3));
            Assert.True(totalDeliveryReady, "Live Support Worker did not deliver multi-owner Support notifications within three minutes.");
            var allInbox = new List<double>(); var allWork = new List<double>(); var allInboxCommands = new List<int>(); var allWorkCommands = new List<int>(); var inboxErrors = 0; var workErrors = 0;
            foreach (var owner in ownerClients)
            {
                var inboxPath = $"/api/v1/notifications?legalEntityId={facts.EntityId:D}&pageSize=50&unreadOnly=true";
                var workPath = $"/api/v1/support/work/mine?legalEntityId={facts.EntityId:D}&pageSize=50";
                var inbox = await MeasureAsync(owner.Client, inboxPath, samples);
                var work = await MeasureAsync(owner.Client, workPath, samples);
                Assert.Equal(samples, inbox.QueryCounts.Count); Assert.Equal(samples, work.QueryCounts.Count);
                allInbox.AddRange(inbox.Timings); allWork.AddRange(work.Timings); allInboxCommands.AddRange(inbox.QueryCounts); allWorkCommands.AddRange(work.QueryCounts);
                inboxErrors += inbox.Errors; workErrors += work.Errors;
                ownerMeasures.Add(new { identity = owner.IdentityId, assignedItems = ownerAssignment[owner.IdentityId].Count,
                    unread = new { p50Ms = P(inbox.Timings, .50), p95Ms = P(inbox.Timings, .95), p99Ms = P(inbox.Timings, .99), errors = inbox.Errors, queryCounts = inbox.QueryCounts },
                    work = new { p50Ms = P(work.Timings, .50), p95Ms = P(work.Timings, .95), p99Ms = P(work.Timings, .99), errors = work.Errors, queryCounts = work.QueryCounts } });
            }
            var plans = await ReadPlansAsync(admin, facts, ownerClients.Select(x => x.IdentityId).ToArray());
            var path = Path.Combine(repository.FullName, "artifacts", "performance", "eoe-p101", "eoe-p2", "support-work-500.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                measuredAtUtc = DateTimeOffset.UtcNow, sampleCountPerOwnerAndEndpoint = samples, workloadItems = workload,
                ownerCommands = new { creates = new { samples = createTimings.Count, p95Ms = P(createTimings, .95), queryCounts = createCommandCounts }, assigns = new { samples = assignTimings.Count, p95Ms = P(assignTimings, .95), queryCounts = assignCommandCounts }, errors = writeErrors },
                endpoints = new { unread = new { p50Ms = P(allInbox, .50), p95Ms = P(allInbox, .95), p99Ms = P(allInbox, .99), errors = inboxErrors, queryCounts = allInboxCommands },
                    ownerWork = new { p50Ms = P(allWork, .50), p95Ms = P(allWork, .95), p99Ms = P(allWork, .99), errors = workErrors, queryCounts = allWorkCommands }, owners = ownerMeasures },
                explainAnalyze = plans
            }, ReportJsonOptions));
            Assert.Equal(0, writeErrors + inboxErrors + workErrors);
            Assert.Equal(workload, createCommandCounts.Count); Assert.Equal(workload, assignCommandCounts.Count);
            Assert.True(P(allInbox, .95) <= 500, $"Unread p95 {P(allInbox, .95):F1}ms exceeds 500ms.");
            Assert.True(P(allWork, .95) <= 1500, $"Support work p95 {P(allWork, .95):F1}ms exceeds 1500ms.");
        }
        finally
        {
            if (!worker.HasExited) { worker.Kill(true); worker.WaitForExit(30_000); }
            worker.Dispose();
            foreach (var owner in ownerClients) owner.Client.Dispose();
            if (caseIds.Count > 0)
                await DeleteCasesAsync(admin, facts.TenantId, caseIds.ToArray());
        }
    }

    private static async Task<(List<double> Timings, List<int> QueryCounts, int Errors)> MeasureAsync(HttpClient client, string path, int count)
    {
        var times = new List<double>(count); var queries = new List<int>(count); var errors = 0;
        for (var i = 0; i < count; i++)
        {
            var watch = Stopwatch.StartNew(); using var response = await client.GetAsync(path); watch.Stop(); times.Add(watch.Elapsed.TotalMilliseconds);
            if (!response.IsSuccessStatusCode) errors++;
            if (ReadCommandCount(response) is { } number) queries.Add(number);
        }
        return (times, queries, errors);
    }
    private static int? ReadCommandCount(HttpResponseMessage response) => response.Headers.TryGetValues("X-Todir-Db-Commands", out var values) && int.TryParse(values.FirstOrDefault(), out var count) ? count : null;

    private static async Task<string> ReadCsrfTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()
            ?? throw new InvalidOperationException("The authenticated acceptance fixture did not return a CSRF token.");
    }

    private static async Task<HttpResponseMessage> SendWithTokenAsync(HttpClient client, HttpMethod method, string path, object body, string csrfToken, string? idempotencyKey)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrfToken);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task DeleteCasesAsync(string connectionString, Guid tenantId, Guid[] caseIds)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var table in new[] { "support_case_privacy_control", "support_case_attachment", "support_case_sla_pause", "support_case_sla_event", "support_case_sla", "support_case_csat", "support_escalation", "support_handoff", "support_phone_interaction", "support_case_reference", "support_case_routing_decision", "support_message", "support_case_assignment", "support_case_state_history", "support_conversation", "support_case" })
        {
            var predicate = table == "support_case" ? "id=any($2::uuid[])" : "case_id=any($2::uuid[])";
            await using var command = new NpgsqlCommand($"delete from business_support.{table} where tenant_id=$1 and {predicate}", connection);
            command.Parameters.AddWithValue(tenantId);
            command.Parameters.AddWithValue(caseIds);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<object[]> ReadPlansAsync(string connectionString, (Guid TenantId, Guid EntityId, Guid PartyId, Guid AdminIdentityId, (Guid IdentityId, string Email)[] Owners) facts, Guid[] ownerIds)
    {
        var plans = new List<object>(); await using var c = new NpgsqlConnection(connectionString); await c.OpenAsync();
        var queries = new[] {
            "explain (analyze,buffers,format text) select c.id,c.case_number,c.subject,c.status,c.priority,c.severity,c.assigned_queue_id,coalesce(s.next_response_due_at,s.resolution_due_at),assignment.reason,c.updated_at,q.name,assignee.display_name from business_support.support_case c left join business_support.support_case_sla s on s.tenant_id=c.tenant_id and s.case_id=c.id left join business_support.support_queue q on q.tenant_id=c.tenant_id and q.id=c.assigned_queue_id left join platform.membership assignee on assignee.tenant_id=c.tenant_id and assignee.identity_id=c.assigned_agent_id and assignee.status='Active' left join lateral (select a.reason from business_support.support_case_assignment a where a.tenant_id=c.tenant_id and a.case_id=c.id order by a.assigned_at desc,a.id desc limit 1) assignment on true where c.tenant_id=$1 and c.legal_entity_id=$2 and c.status in ('New','Open') and (($3::uuid is null and c.assigned_agent_id=$4) or ($3::uuid is not null and c.assigned_queue_id=$3)) and ($5::timestamptz is null or (c.updated_at,c.id)<($5,$6)) order by c.updated_at desc,c.id desc limit $7",
            "explain (analyze,buffers,format text) select n.id,n.legal_entity_id,n.owner_module,n.owner_entity_type,n.owner_entity_id,n.resource_version,n.policy_version_id,n.title_key,n.summary_key,n.created_at,r.read_at from platform.notification_occurrence_recipient r join platform.notification_occurrence n on n.tenant_id=r.tenant_id and n.id=r.notification_id where r.tenant_id=$1 and r.membership_id=(select id from platform.membership where tenant_id=$1 and identity_id=$3 and status='Active' limit 1) and n.legal_entity_id=$2 and (n.expires_at is null or n.expires_at>now()) and r.read_at is null order by n.created_at desc,n.id desc limit $4"
        };
        foreach (var ownerId in ownerIds) for (var index = 0; index < queries.Length; index++)
        {
            await using var cmd = new NpgsqlCommand(queries[index], c);
            cmd.Parameters.AddWithValue(facts.TenantId); cmd.Parameters.AddWithValue(facts.EntityId);
            if (index == 0)
            {
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = DBNull.Value });
                cmd.Parameters.AddWithValue(ownerId);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = DBNull.Value });
                cmd.Parameters.AddWithValue(51);
            }
            else
            {
                cmd.Parameters.AddWithValue(ownerId);
                cmd.Parameters.AddWithValue(51);
            }
            await using var rd = await cmd.ExecuteReaderAsync(); var lines = new List<string>(); while (await rd.ReadAsync()) lines.Add(rd.GetString(0));
            plans.Add(new { ownerIdentityId = ownerId, endpoint = index == 0 ? "support-work" : "notifications-unread", plan = string.Join(Environment.NewLine, lines) });
        }
        return plans.ToArray();
    }

    private static async Task<(Guid TenantId, Guid EntityId, Guid PartyId, Guid AdminIdentityId, (Guid IdentityId, string Email)[] Owners)> ReadSeedAsync(string cs)
    {
        await using var c = new NpgsqlConnection(cs); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("select t.id,le.id,p.id,i.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id join platform.identity i on i.tenant_id=t.id and i.login_prefix='admin' where t.slug='atlas-trading' order by le.id,p.id limit 1", c);
        await using var r = await cmd.ExecuteReaderAsync(); if (!await r.ReadAsync()) throw new InvalidOperationException("Atlas Development Seed tenant/entity/customer/admin lookup returned no row.");
        var baseFacts = (r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3));
        await r.CloseAsync();
        await using var ownerCommand = new NpgsqlCommand("select id,email from platform.identity where tenant_id=$1 and login_prefix in ('support-agent','support-supervisor','support-manager') and status='Active' order by login_prefix", c);
        ownerCommand.Parameters.AddWithValue(baseFacts.Item1);
        var owners = new List<(Guid IdentityId, string Email)>(); await using var ownerReader = await ownerCommand.ExecuteReaderAsync(); while (await ownerReader.ReadAsync()) owners.Add((ownerReader.GetGuid(0), ownerReader.GetString(1)));
        if (owners.Count < 3) throw new InvalidOperationException("Atlas Development Seed must provide three active Support owner identities for the multi-owner workload.");
        return (baseFacts.Item1, baseFacts.Item2, baseFacts.Item3, baseFacts.Item4, owners.ToArray());
    }
    private static async Task LoginAsync(HttpClient c, string email = "admin@atlas.com") { using var r = await SendAsync(c, HttpMethod.Post, "/api/v1/auth/login", new { email, password = Required("SEED_DEFAULT_PASSWORD") }, null); Assert.Equal(HttpStatusCode.OK, r.StatusCode); }
    private static async Task<HttpResponseMessage> SendAsync(HttpClient c, HttpMethod method, string path, object body, string? key)
    {
        using var csrfResponse = await c.GetAsync("/api/v1/auth/csrf"); Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<JsonElement>(); using var req = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        req.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); if (key is not null) req.Headers.Add("Idempotency-Key", key); return await c.SendAsync(req);
    }
    private static async Task<bool> EventuallyAsync(Func<Task<bool>> action, TimeSpan timeout) { var until = DateTimeOffset.UtcNow + timeout; while (DateTimeOffset.UtcNow < until) { if (await action()) return true; await Task.Delay(500); } return false; }
    private static double P(List<double> xs, double p) => xs.Order().ElementAt((int)Math.Ceiling(xs.Count * p) - 1);
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Required acceptance environment value {name} is missing.");
    private static Process StartWorker(string root, string connectionString, string host)
    {
        var process = new Process { StartInfo = new ProcessStartInfo("dotnet", "run --project backend/Worker/Worker.csproj -c Release --no-build --no-restore --no-launch-profile") { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true } };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) Console.WriteLine($"[P2 Support Worker] {e.Data}"); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Console.Error.WriteLine($"[P2 Support Worker] {e.Data}"); };
        process.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development";
        process.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString;
        process.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = host;
        process.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = Required("TODIR_RABBITMQ_PORT");
        process.StartInfo.Environment["TODIR_RABBITMQ_USER"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "eoe_accept";
        process.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = Required("TODIR_RABBITMQ_PASSWORD");
        process.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        process.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true";
        process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); return process;
    }
}
