using Core.Transactions;
using Core.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Entities;
using Modules.Purchasing.Repositories;
using Npgsql;
using Shared.Primitives.Identifiers;
using System.Net;
using System.Net.Http.Json;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace KernelIntegrationTests;

[Collection("P4 Purchasing lifecycle acceptance")]
public sealed class PurchasingLifecycleAcceptanceTests
{
    private static readonly JsonSerializerOptions PerformanceJsonOptions = new() { WriteIndented = true };
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid MainEntity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly Guid SecondaryEntity = Guid.Parse("d8eb39bb-b048-7c5d-bacd-e3a923eee21c");

    [Fact(DisplayName = "EOE-P4 authorized creator issues a no-approval PO through the live API contract")]
    public async Task NoApprovalIssueUsesCreatePermissionAndPreservesTheNumber()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("TODIR_DATABASE_CONNECTION must target the canonical local Development database.");
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("TODIR_P04_ADMIN_CONNECTION is required to restore the Development test identity after acceptance.");
        var password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? "Bc01Http20261125";
        var previousAuth = await ReadAdminAuthenticationAsync(adminConnectionString);
        var supplierId = await FindExistingSupplierAsync(connectionString, MainEntity);
        var product = await FindExistingPurchaseLineAsync(connectionString, MainEntity);
        var budget = await FindExistingBudgetBucketAsync(connectionString, MainEntity);
        var orderId = Guid.Empty;
        try
        {
            await ExecuteAdminAsync(adminConnectionString,
                "update platform.identity set password_hash=$1,must_change_password=false,status='Active',security_stamp=gen_random_uuid(),version=version+1 where tenant_id=$2 and email='admin@atlas.com'",
                IdentityConventions.HashPassword(password), Tenant.Value);

            var requestErrors = new CapturingLoggerProvider();
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                .UseEnvironment("Development")
                .ConfigureLogging(logging => logging.AddProvider(requestErrors).SetMinimumLevel(LogLevel.Error))
                .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connectionString }))
                .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
                .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await LoginAsync(client, "admin@atlas.com", password);

            var create = await PostWithCsrfAsync(client,
                $"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders",
                new
                {
                    legalEntityId = MainEntity,
                    branchId = (Guid?)null,
                    supplierPartyId = supplierId,
                    currencyCode = "EGP",
                    orderDate = budget.PeriodStart.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    priceListId = (Guid?)null,
                    approvalRequired = false,
                    projectId = (Guid?)null,
                    budgetBucketId = (Guid?)budget.Id,
                    lines = new[] { new { productVariantId = (Guid?)product.VariantId, unitOfMeasureId = (Guid?)product.UnitId, unitCode = product.UnitCode, description = "P4 live API issue fixture", quantity = 1m, unitPrice = 1m, priceOverrideReason = "Acceptance fixture" } }
                });
            var createContent = await create.Content.ReadAsStringAsync();
            Assert.True(create.StatusCode == HttpStatusCode.Created, $"Unexpected PO creation response {(int)create.StatusCode}: {createContent}. Server errors: {requestErrors.Errors}");
            orderId = Guid.Parse((await ReadJsonAsync(create)).GetString()!);
            var read = await client.GetAsync($"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders/{orderId:D}");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            var draft = await ReadJsonAsync(read);
            Assert.Equal("Draft", draft.GetProperty("state").GetString());
            Assert.Equal("NotRequired", draft.GetProperty("approvalState").GetString());
            Assert.True(draft.GetProperty("documentNumber").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined);

            var issueRequest = new { version = draft.GetProperty("version").GetInt64(), idempotencyKey = $"eoe-p4-api-issue:{Guid.CreateVersion7():D}", reason = "Authorized Purchasing issuance" };
            var issuePath = $"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders/{orderId:D}/issue";
            using var issue = await PostWithCsrfAsync(client, issuePath, issueRequest);
            Assert.Equal(HttpStatusCode.OK, issue.StatusCode);
            using var replay = await PostWithCsrfAsync(client, issuePath, issueRequest);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal(issueRequest.version + 1, await replay.Content.ReadFromJsonAsync<long>());
            using var conflictingReplay = await PostWithCsrfAsync(client, issuePath, issueRequest with { reason = "Different command body" });
            Assert.Equal(HttpStatusCode.Conflict, conflictingReplay.StatusCode);

            using var issuedRead = await client.GetAsync($"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders/{orderId:D}");
            var issued = await ReadJsonAsync(issuedRead);
            var number = issued.GetProperty("documentNumber").GetString();
            Assert.Matches("^PO-[0-9]{6}$", number);
            Assert.Equal("Approved", issued.GetProperty("state").GetString());
            Assert.Equal("NotRequired", issued.GetProperty("approvalState").GetString());

            using var cancellation = await PostWithCsrfAsync(client,
                $"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders/{orderId:D}/cancel-remaining",
                new { version = issued.GetProperty("version").GetInt64(), idempotencyKey = $"eoe-p4-api-cleanup:{Guid.CreateVersion7():D}", reason = "Acceptance fixture cleanup" });
            Assert.Equal(HttpStatusCode.OK, cancellation.StatusCode);
            using var cancelledRead = await client.GetAsync($"/api/v1/purchasing/legal-entities/{MainEntity:D}/purchase-orders/{orderId:D}");
            var cancelled = await ReadJsonAsync(cancelledRead);
            Assert.Equal("Cancelled", cancelled.GetProperty("state").GetString());
            Assert.Equal(number, cancelled.GetProperty("documentNumber").GetString());
        }
        finally
        {
            if (orderId != Guid.Empty)
                await CancelFixtureIfOpenAsync(connectionString, orderId, previousAuth.IdentityId);
            await RestoreAdminAuthenticationAsync(adminConnectionString, previousAuth);
        }
    }

    [Fact(DisplayName = "EOE-P4 no-approval PO issue allocates one durable number and replays idempotently")]
    public async Task NoApprovalIssueIsAuthorizedByPurchasingCapabilityAndReplaySafe()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("TODIR_DATABASE_CONNECTION must target the canonical local Development database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connectionString }))
            .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        var repository = factory.Services.GetRequiredService<PurchasingRepository>();
        var supplierId = await FindExistingSupplierAsync(connectionString, SecondaryEntity);
        var actor = Guid.CreateVersion7();
        var correlation = Guid.CreateVersion7();
        var created = new List<(Guid Id, long Version)>();

        async Task<Guid> CreateDraftAsync()
        {
            var request = new CreatePurchaseOrderRequest(SecondaryEntity, null, supplierId, "EGP",
                new DateOnly(2027, 1, 15), null, false,
                [new PurchaseOrderLineRequest(null, null, "EA", "P4 issue acceptance fixture", 1m, 1m)]);
            var id = await repository.CreateAsync(Tenant, actor, request, false,
                [new PurchasingRepository.ResolvedLine(null, null, "EA", "P4 issue acceptance fixture", 1m, 1m, null, null)],
                correlation, CancellationToken.None);
            created.Add((id, 1));
            return id;
        }

        try
        {
            var id = await CreateDraftAsync();
            var draft = await repository.GetAsync(Tenant, SecondaryEntity, id, true, CancellationToken.None);
            Assert.NotNull(draft);
            Assert.Equal("Draft", draft!.State);
            Assert.Equal("NotRequired", draft.ApprovalState);
            Assert.Null(draft.DocumentNumber);

            var key = $"eoe-p4-issue:{Guid.CreateVersion7():D}";
            var issue = new PurchaseOrderCommandRequest(draft.Version, key, "Authorized purchasing issuance");
            var issuedVersion = await repository.IssueAsync(Tenant, actor, SecondaryEntity, id, issue, correlation, CancellationToken.None);
            Assert.Equal(draft.Version + 1, issuedVersion);
            Assert.Equal(issuedVersion, await repository.IssueAsync(Tenant, actor, SecondaryEntity, id, issue, correlation, CancellationToken.None));

            var conflict = await Assert.ThrowsAsync<PurchasingException>(() => repository.IssueAsync(Tenant, actor,
                SecondaryEntity, id, issue with { Reason = "Conflicting reuse" }, correlation, CancellationToken.None));
            Assert.Equal("purchasing.idempotency_conflict", conflict.Code);
            var stale = await Assert.ThrowsAsync<PurchasingException>(() => repository.IssueAsync(Tenant, actor,
                SecondaryEntity, id, issue with { Version = draft.Version, IdempotencyKey = $"eoe-p4-stale:{Guid.CreateVersion7():D}" },
                correlation, CancellationToken.None));
            Assert.Equal("purchasing.po_stale", stale.Code);

            var issued = await repository.GetAsync(Tenant, SecondaryEntity, id, true, CancellationToken.None);
            Assert.NotNull(issued);
            Assert.Equal("Approved", issued!.State);
            Assert.Equal("NotRequired", issued.ApprovalState);
            Assert.Matches("^PO-[0-9]{6}$", issued.DocumentNumber);
            var orderNumber = issued.DocumentNumber;
            var commandCount = await ScalarAsync<long>(connectionString,
                "select count(*) from business_purchasing.purchase_order_command where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3",
                Tenant.Value, SecondaryEntity, id);
            Assert.Equal(1L, commandCount);

            var wrongEntity = await Assert.ThrowsAsync<PurchasingException>(() => repository.IssueAsync(Tenant, actor,
                Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528"), id,
                new(issued.Version, $"eoe-p4-cross-entity:{Guid.CreateVersion7():D}"), correlation, CancellationToken.None));
            Assert.Equal("purchasing.po_not_found", wrongEntity.Code);

            var cancelKey = $"eoe-p4-cleanup:{Guid.CreateVersion7():D}";
            var cancelledVersion = await repository.CancelAsync(Tenant, actor, SecondaryEntity, id,
                new(issued.Version, cancelKey, "Acceptance fixture cleanup"), correlation, CancellationToken.None);
            created[^1] = (id, cancelledVersion);
            var cancelled = await repository.GetAsync(Tenant, SecondaryEntity, id, true, CancellationToken.None);
            Assert.NotNull(cancelled);
            Assert.Equal("Cancelled", cancelled!.State);
            Assert.Equal(orderNumber, cancelled.DocumentNumber);
            Assert.Equal(2L, await ScalarAsync<long>(connectionString,
                "select count(*) from business_purchasing.purchase_order_command where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3",
                Tenant.Value, SecondaryEntity, id));

            var racingId = await CreateDraftAsync();
            var racing = await repository.GetAsync(Tenant, SecondaryEntity, racingId, true, CancellationToken.None);
            Assert.NotNull(racing);
            async Task<bool> TryIssueAsync(string suffix)
            {
                try
                {
                    await repository.IssueAsync(Tenant, actor, SecondaryEntity, racingId,
                        new(racing!.Version, $"eoe-p4-race-{suffix}:{Guid.CreateVersion7():D}"), correlation, CancellationToken.None);
                    return true;
                }
                catch (PurchasingException exception) when (exception.Code == "purchasing.po_stale") { return false; }
            }

            var racingResults = await Task.WhenAll(TryIssueAsync("a"), TryIssueAsync("b"));
            Assert.Single(racingResults, result => result);
            var raced = await repository.GetAsync(Tenant, SecondaryEntity, racingId, true, CancellationToken.None);
            Assert.NotNull(raced);
            Assert.Matches("^PO-[0-9]{6}$", raced!.DocumentNumber);
            created[^1] = (racingId, raced.Version);
            Assert.Equal(1L, await ScalarAsync<long>(connectionString,
                "select count(*) from business_purchasing.purchase_order_command where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3",
                Tenant.Value, SecondaryEntity, racingId));

            var concurrentA = await CreateDraftAsync();
            var concurrentB = await CreateDraftAsync();
            var concurrentOrderA = await repository.GetAsync(Tenant, SecondaryEntity, concurrentA, true, CancellationToken.None);
            var concurrentOrderB = await repository.GetAsync(Tenant, SecondaryEntity, concurrentB, true, CancellationToken.None);
            Assert.NotNull(concurrentOrderA);
            Assert.NotNull(concurrentOrderB);
            var concurrentIssues = await Task.WhenAll(
                repository.IssueAsync(Tenant, actor, SecondaryEntity, concurrentA,
                    new(concurrentOrderA!.Version, $"eoe-p4-number-race-a:{Guid.CreateVersion7():D}"), correlation, CancellationToken.None),
                repository.IssueAsync(Tenant, actor, SecondaryEntity, concurrentB,
                    new(concurrentOrderB!.Version, $"eoe-p4-number-race-b:{Guid.CreateVersion7():D}"), correlation, CancellationToken.None));
            Assert.Equal(2, concurrentIssues.Length);
            var concurrentIssuedA = await repository.GetAsync(Tenant, SecondaryEntity, concurrentA, true, CancellationToken.None);
            var concurrentIssuedB = await repository.GetAsync(Tenant, SecondaryEntity, concurrentB, true, CancellationToken.None);
            Assert.NotNull(concurrentIssuedA);
            Assert.NotNull(concurrentIssuedB);
            Assert.Matches("^PO-[0-9]{6}$", concurrentIssuedA!.DocumentNumber);
            Assert.Matches("^PO-[0-9]{6}$", concurrentIssuedB!.DocumentNumber);
            Assert.NotEqual(concurrentIssuedA.DocumentNumber, concurrentIssuedB.DocumentNumber);
            created[^2] = (concurrentA, concurrentIssuedA.Version);
            created[^1] = (concurrentB, concurrentIssuedB.Version);
        }
        finally
        {
            foreach (var fixture in created)
            {
                var current = await repository.GetAsync(Tenant, SecondaryEntity, fixture.Id, true, CancellationToken.None);
                if (current is null || current.State is "Cancelled" or "Closed") continue;
                try
                {
                    await repository.CancelAsync(Tenant, actor, SecondaryEntity, fixture.Id,
                        new(current.Version, $"eoe-p4-final-cleanup:{fixture.Id:D}", "Acceptance fixture cleanup"),
                        correlation, CancellationToken.None);
                }
                catch (PurchasingException exception) when (exception.Code == "purchasing.po_already_closed") { }
            }
        }
    }

    [Fact(DisplayName = "EOE-P4 searches and paginates 500 distinct zero-value Purchasing drafts")]
    public async Task SearchesFiveHundredDistinctPurchasingDrafts()
    {
        const int fixtureCount = 500;
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("TODIR_DATABASE_CONNECTION must target canonical Development.");
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("TODIR_P04_ADMIN_CONNECTION is required to restore the Development identity.");
        var password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD")
            ?? throw new InvalidOperationException("SEED_DEFAULT_PASSWORD is required for canonical Development acceptance.");
        var previousAuth = await ReadAdminAuthenticationAsync(adminConnectionString);
        var previousSqlCount = Environment.GetEnvironmentVariable("TODIR_PERFORMANCE_SQL_COUNT");
        Environment.SetEnvironmentVariable("TODIR_PERFORMANCE_SQL_COUNT", "true");
        var supplierId = await FindExistingSupplierAsync(connectionString, SecondaryEntity);
        var fixtureRun = Guid.CreateVersion7().ToString("N");
        var created = new List<Guid>(fixtureCount);
        var baselineDraftCount = await ScalarAsync<long>(connectionString,
            "select count(*) from business_purchasing.purchase_order where tenant_id=$1 and legal_entity_id=$2 and supplier_party_id=$3 and state='Draft'",
            Tenant.Value, SecondaryEntity, supplierId);
        try
        {
            await ExecuteAdminAsync(adminConnectionString,
                "update platform.identity set password_hash=$1,must_change_password=false,status='Active',security_stamp=gen_random_uuid(),version=version+1 where tenant_id=$2 and email='admin@atlas.com'",
                IdentityConventions.HashPassword(password), Tenant.Value);
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                .UseEnvironment("Development")
                .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connectionString }))
                .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
                .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
            var repository = factory.Services.GetRequiredService<PurchasingRepository>();
            for (var index = 0; index < fixtureCount; index++)
            {
                var request = new CreatePurchaseOrderRequest(SecondaryEntity, null, supplierId, "EGP",
                    DateOnly.FromDateTime(DateTime.UtcNow), null, false, [new PurchaseOrderLineRequest(null, null, "EA",
                        $"P4 search fixture {fixtureRun} {index:D3}", 1m, 0m, "Zero-value performance fixture")],
                    BudgetBucketId: null);
                var id = await repository.CreateAsync(Tenant, previousAuth.IdentityId, request, false,
                    [new PurchasingRepository.ResolvedLine(null, null, "EA", $"P4 search fixture {fixtureRun} {index:D3}", 1m, 0m, null, "Zero-value performance fixture")],
                    Guid.CreateVersion7(), CancellationToken.None);
                created.Add(id);
            }

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await LoginAsync(client, "admin@atlas.com", password);
            var listPath = $"/api/v1/purchasing/legal-entities/{SecondaryEntity:D}/purchase-orders?state=Draft&search={supplierId:D}";
            var first = await client.GetAsync($"{listPath}&page=1&pageSize=100");
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var firstPage = await ReadJsonAsync(first);
            var totalCount = firstPage.GetProperty("totalCount").GetInt32();
            Assert.Equal(checked((int)baselineDraftCount + fixtureCount), totalCount);
            var pageCount = (int)Math.Ceiling(totalCount / 100d);
            var allIds = new List<Guid>(totalCount);
            var pageCommands = new List<int>();
            for (var page = 1; page <= pageCount; page++)
            {
                using var response = await client.GetAsync($"{listPath}&page={page}&pageSize=100");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var count = int.Parse(response.Headers.GetValues("X-Todir-Db-Commands").Single(), System.Globalization.CultureInfo.InvariantCulture);
                pageCommands.Add(count);
                var payload = await ReadJsonAsync(response);
                Assert.Equal(totalCount, payload.GetProperty("totalCount").GetInt32());
                allIds.AddRange(payload.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
            }
            Assert.Equal(totalCount, allIds.Count);
            Assert.Equal(totalCount, allIds.Distinct().Count());
            Assert.All(created, id => Assert.Contains(id, allIds));

            var latencies = new List<double>(50);
            var commandCounts = new List<int>(50);
            var errors = 0;
            for (var index = 0; index < 50; index++)
            {
                var page = 1 + (index % pageCount);
                var timer = Stopwatch.StartNew();
                using var response = await client.GetAsync($"{listPath}&page={page}&pageSize=100");
                timer.Stop();
                latencies.Add(timer.Elapsed.TotalMilliseconds);
                if (!response.IsSuccessStatusCode) errors++;
                var payload = await ReadJsonAsync(response);
                if (payload.GetProperty("items").GetArrayLength() > 100) errors++;
                commandCounts.Add(int.Parse(response.Headers.GetValues("X-Todir-Db-Commands").Single(), System.Globalization.CultureInfo.InvariantCulture));
            }
            Assert.Equal(0, errors);
            var sorted = latencies.Order().ToArray();
            var report = new
            {
                source = "Canonical Development Purchasing owner API and owner repository fixture setup",
                testOwnedRun = fixtureRun,
                fixture = new { distinctNonPostedDrafts = created.Count, totalAmountPerDraft = 0m, temporaryReservationsHaveZeroAmount = true },
                search = new { query = "existing supplier identifier", state = "Draft", totalCount, pagesAt100 = pageCount, returnedIds = allIds.Count, distinctIds = allIds.Distinct().Count(), allFixtureIdsPresent = created.All(allIds.Contains) },
                measurement = new { samples = latencies.Count, p50Ms = Percentile(sorted, .50), p95Ms = Percentile(sorted, .95), p99Ms = Percentile(sorted, .99), databaseCommands = commandCounts, paginationCommands = pageCommands, errors }
            };
            var repositoryRoot = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? Directory.GetCurrentDirectory());
            while (repositoryRoot is not null && !File.Exists(Path.Combine(repositoryRoot.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repositoryRoot = repositoryRoot.Parent;
            if (repositoryRoot is null) throw new InvalidOperationException("Repository root was not found for the durable P4 performance result.");
            var output = Path.Combine(repositoryRoot.FullName, "artifacts", "performance", "eoe-p4", "purchasing-500-distinct-po-search.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            await File.WriteAllTextAsync(output, JsonSerializer.Serialize(report, PerformanceJsonOptions));
            Assert.Equal(50, commandCounts.Count);
            Assert.True(sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * .95) - 1, 0, sorted.Length - 1)] <= 300,
                "The measured 500-record Purchasing search p95 must remain within the established 300 ms owner API budget.");
        }
        finally
        {
            if (created.Count > 0)
            {
                var cleanupFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                    .UseEnvironment("Development")
                    .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                        new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connectionString }))
                    .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
                    .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
                try
                {
                    var repository = cleanupFactory.Services.GetRequiredService<PurchasingRepository>();
                    foreach (var id in created)
                    {
                        var order = await repository.GetAsync(Tenant, SecondaryEntity, id, true, CancellationToken.None);
                        if (order is not null && order.State is not ("Cancelled" or "Closed"))
                            await repository.CancelAsync(Tenant, previousAuth.IdentityId, SecondaryEntity, id,
                                new(order.Version, $"eoe-p4-search-cleanup:{fixtureRun}:{id:D}", "P4 search fixture cleanup"),
                                Guid.CreateVersion7(), CancellationToken.None);
                    }
                }
                finally { cleanupFactory.Dispose(); }
            }
            await RestoreAdminAuthenticationAsync(adminConnectionString, previousAuth);
            Environment.SetEnvironmentVariable("TODIR_PERFORMANCE_SQL_COUNT", previousSqlCount);
        }
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        if (sorted.Length == 0) return 0;
        return Math.Round(sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * percentile) - 1, 0, sorted.Length - 1)], 2);
    }

    private static async Task<Guid> FindExistingSupplierAsync(string connectionString, Guid entity)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            scope.Parameters.AddWithValue(Tenant.Value.ToString("D"));
            await scope.ExecuteScalarAsync();
        }
        await using var command = new NpgsqlCommand("select supplier_party_id from business_purchasing.purchase_order where tenant_id=$1 and legal_entity_id=$2 order by created_at desc limit 1", connection);
        command.Parameters.AddWithValue(Tenant.Value); command.Parameters.AddWithValue(entity);
        var result = await command.ExecuteScalarAsync();
        return result is Guid id ? id : throw new InvalidOperationException("No existing Development supplier relationship was available for the cancellable issuance fixture.");
    }

    private static async Task<(Guid VariantId, Guid UnitId, string UnitCode)> FindExistingPurchaseLineAsync(string connectionString, Guid entity)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        { scope.Parameters.AddWithValue(Tenant.Value.ToString("D")); await scope.ExecuteScalarAsync(); }
        await using var command = new NpgsqlCommand("select product_variant_id,unit_of_measure_id,coalesce(unit_code,'EA') from business_purchasing.purchase_order_line where tenant_id=$1 and legal_entity_id=$2 and product_variant_id is not null and unit_of_measure_id is not null order by created_at desc limit 1", connection);
        command.Parameters.AddWithValue(Tenant.Value); command.Parameters.AddWithValue(entity);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? (reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2)) : throw new InvalidOperationException("No existing Development product and unit relationship was available for the cancellable issuance fixture.");
    }

    private static async Task<(Guid Id, DateOnly PeriodStart)> FindExistingBudgetBucketAsync(string connectionString, Guid entity)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        { scope.Parameters.AddWithValue(Tenant.Value.ToString("D")); await scope.ExecuteScalarAsync(); }
        await using var command = new NpgsqlCommand("select b.id,b.period_start from business_planning.budget_control_bucket b join business_planning.budget_control_policy p on p.tenant_id=b.tenant_id and p.id=b.policy_id where b.tenant_id=$1 and b.legal_entity_id=$2 and b.metric_code='OPEX' and b.dimension_key='{}'::jsonb and p.active order by b.period_start desc limit 1", connection);
        command.Parameters.AddWithValue(Tenant.Value); command.Parameters.AddWithValue(entity);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? (reader.GetGuid(0), reader.GetFieldValue<DateOnly>(1)) : throw new InvalidOperationException("No existing active Development OPEX bucket was available for the issuance fixture.");
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string path, object body)
    {
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<AdminAuthenticationState> ReadAdminAuthenticationAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select id,password_hash,must_change_password,status,security_stamp,version from platform.identity where tenant_id=$1 and email='admin@atlas.com'", connection);
        command.Parameters.AddWithValue(Tenant.Value);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The authorized Development admin identity is unavailable.");
        return new(reader.GetGuid(0), reader.GetString(1), reader.GetBoolean(2), reader.GetString(3), reader.GetGuid(4), reader.GetInt64(5));
    }

    private static async Task RestoreAdminAuthenticationAsync(string connectionString, AdminAuthenticationState state)
    {
        await ExecuteAdminAsync(connectionString,
            "update platform.identity set password_hash=$1,must_change_password=$2,status=$3,security_stamp=$4,version=$5 where tenant_id=$6 and id=$7",
            state.PasswordHash, state.MustChangePassword, state.Status, state.SecurityStamp, state.Version, Tenant.Value, state.IdentityId);
    }

    private static async Task ExecuteAdminAsync(string connectionString, string sql, params object?[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task CancelFixtureIfOpenAsync(string connectionString, Guid orderId, Guid actorId)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connectionString }))
            .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        var repository = factory.Services.GetRequiredService<PurchasingRepository>();
        var current = await repository.GetAsync(Tenant, SecondaryEntity, orderId, true, CancellationToken.None);
        if (current is null || current.State is "Cancelled" or "Closed") return;
        await repository.CancelAsync(Tenant, actorId, SecondaryEntity, orderId,
            new(current.Version, $"eoe-p4-api-final-cleanup:{orderId:D}", "Acceptance fixture cleanup"),
            Guid.CreateVersion7(), CancellationToken.None);
    }

    private static async Task<T> ScalarAsync<T>(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        scope.Parameters.AddWithValue(Tenant.Value.ToString("D"));
        await scope.ExecuteScalarAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        var result = await command.ExecuteScalarAsync();
        return result is T typed ? typed : (T)Convert.ChangeType(result!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record AdminAuthenticationState(Guid IdentityId, string PasswordHash, bool MustChangePassword,
        string Status, Guid SecurityStamp, long Version);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> errors = [];
        public string Errors { get { lock (errors) return string.Join(Environment.NewLine, errors); } }
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, errors);
        public void Dispose() { }
        private sealed class CapturingLogger(string category, List<string> errors) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (exception is null) return;
                lock (errors) errors.Add($"{category}: {formatter(state, exception)} {exception}");
            }
        }
    }
}
