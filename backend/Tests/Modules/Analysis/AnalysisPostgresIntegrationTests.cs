using Modules.Analysis;
using Modules.Invoicing.Repositories;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Sdk;

namespace Modules.Analysis.Tests;

[Collection("analysis-postgres")]
public sealed class AnalysisPostgresIntegrationTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly TenantId OtherTenant = new(Guid.Parse("3f93b180-d6a9-3e50-9c92-6be0607e96eb"));
    private static readonly Guid LegalEntityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly Guid OtherLegalEntityId = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");

    [Fact]
    public async Task InvoicingSalesCursorTraversesDeterministicMultilineFixtureAndRejectsForeignSessionCursor()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        var existingLineIds = await GuidSetAsync(admin, "select id from business_invoicing.invoice_line where tenant_id=$1 and legal_entity_id=$2 and invoice_id in (select id from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and lifecycle_state='Finalized' and document_date between '2026-12-01' and '2026-12-03' and (source_module is null or lower(source_module) <> 'pos'))", Tenant.Value, LegalEntityId);
        var partyId = await GuidScalarAsync(admin, "select id from foundation_directory.party order by id limit 1");
        var productId = await GuidScalarAsync(admin, "select id from foundation_catalog.product_variant order by id limit 1");
        var uomId = await GuidScalarAsync(admin, "select id from foundation_catalog.uom order by id limit 1");
        var actorId = await GuidScalarAsync(admin, "select id from platform.identity order by id limit 1");
        var expectedLineIds = new List<Guid>();
        for (var index = 1; index <= 3; index++)
        {
            expectedLineIds.AddRange(await InsertFinalizedInvoiceAsync(
                admin,
                Tenant.Value,
                LegalEntityId,
                partyId,
                productId,
                uomId,
                actorId,
                $"AN-CURSOR-{Guid.NewGuid():N}",
                new DateOnly(2026, 12, index),
                2));
        }

        var source = new InvoicingSalesAnalysisSource(dataSource);
        await using var session = await source.BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 1), new(2026, 12, 3), 1, null, "DocumentDate"));
        var lineIds = new List<Guid>();
        string? cursor = null;
        string? firstCursor = null;
        var completed = false;
        var pageCount = 0;
        do
        {
            var page = await session.ReadPageAsync(cursor);
            pageCount++;
            lineIds.AddRange(page.Items.Where(x => x.SourceLineId is not null).Select(x => x.SourceLineId!.Value));
            cursor = page.NextCursor;
            firstCursor ??= cursor;
            completed = page.Complete;
        } while (!completed);

        Assert.True(pageCount > 1);
        Assert.True(lineIds.Count >= expectedLineIds.Count);
        Assert.All(expectedLineIds, expectedLineId => Assert.Contains(expectedLineId, lineIds));
        Assert.All(existingLineIds, existingLineId => Assert.Contains(existingLineId, lineIds));
        Assert.Equal(lineIds.Count, lineIds.Distinct().Count());
        Assert.Equal(expectedLineIds.Count, expectedLineIds.Distinct().Count());
        Assert.True(session.Metadata.SessionId.Length > 10);
        Assert.True(session.Metadata.WatermarkAvailable);
        Assert.NotNull(session.Metadata.BoundedPopulationFingerprint);
        Assert.NotNull(firstCursor);
        await Assert.ThrowsAsync<ArgumentException>(() => session.ReadPageAsync($"foreign-{firstCursor}"));
    }

    [Fact]
    public async Task InvoicingSalesSourceAcceptsDeclaredHeaderRoundingResidualWithoutAddingItToLineNet()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        var partyId = await GuidScalarAsync(admin, "select id from foundation_directory.party order by id limit 1");
        var productId = await GuidScalarAsync(admin, "select id from foundation_catalog.product_variant order by id limit 1");
        var uomId = await GuidScalarAsync(admin, "select id from foundation_catalog.uom order by id limit 1");
        var actorId = await GuidScalarAsync(admin, "select id from platform.identity order by id limit 1");
        var invoiceId = await InsertFinalizedInvoiceWithRoundingAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, actorId, new(2026, 12, 20));

        await using var session = await new InvoicingSalesAnalysisSource(dataSource)
            .BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 20), new(2026, 12, 20), 10, null, "DocumentDate"));
        var page = await session.ReadPageAsync(null);

        var items = page.Items.Where(item => item.SourceDocumentId == invoiceId).ToArray();
        Assert.Equal(2, items.Length);
        Assert.All(items, item => Assert.True(item.SourceComplete));
        Assert.Equal(10m, items.Sum(item => item.NetAmount));
        Assert.DoesNotContain("analysis.sales_rounding_reconciliation_unverified", page.Warnings);
    }

    [Fact]
    public async Task InvoicingSalesSourceValidatesMultiLevelCorrectionLineageAndFailsClosedOnCycle()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        var partyId = await GuidScalarAsync(admin, "select id from foundation_directory.party order by id limit 1");
        var productId = await GuidScalarAsync(admin, "select id from foundation_catalog.product_variant order by id limit 1");
        var uomId = await GuidScalarAsync(admin, "select id from foundation_catalog.uom order by id limit 1");
        var actorId = await GuidScalarAsync(admin, "select id from platform.identity order by id limit 1");
        var suffix = Guid.NewGuid().ToString("N");
        var originalNumber = $"AN-LINEAGE-O-{suffix}";
        var middleNumber = $"AN-LINEAGE-M-{suffix}";
        var currentNumber = $"AN-LINEAGE-C-{suffix}";
        await InsertFinalizedInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, actorId, originalNumber, new(2026, 12, 21), 1);
        var originalId = await GuidScalarAsync(admin, "select id from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and document_number=$3", Tenant.Value, LegalEntityId, originalNumber);
        var middleId = await InsertDraftInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, middleNumber, new(2026, 12, 21), "CreditNote");
        var currentId = await InsertDraftInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, currentNumber, new(2026, 12, 21), "CreditNote");
        await InsertInvoiceRelationshipAsync(admin, Tenant.Value, LegalEntityId, middleId, originalId);
        await InsertInvoiceRelationshipAsync(admin, Tenant.Value, LegalEntityId, currentId, middleId);
        await FinalizeInvoiceAsync(admin, Tenant.Value, LegalEntityId, middleId, middleNumber, actorId);
        await FinalizeInvoiceAsync(admin, Tenant.Value, LegalEntityId, currentId, currentNumber, actorId);

        await using (var validSession = await new InvoicingSalesAnalysisSource(dataSource)
            .BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 21), new(2026, 12, 21), 100, null, "DocumentDate")))
        {
            var validPage = await validSession.ReadPageAsync(null);
            var validItems = validPage.Items.Where(item => item.SourceDocumentId == middleId || item.SourceDocumentId == currentId).ToArray();
            Assert.Equal(2, validItems.Length);
            Assert.All(validItems, item => Assert.True(item.SourceComplete));
            Assert.Contains(validItems, item => item.SourceDocumentId == middleId && item.RelatedSourceReference == $"invoice:{originalId:D}");
            Assert.Contains(validItems, item => item.SourceDocumentId == currentId && item.RelatedSourceReference == $"invoice:{middleId:D}");
        }

        var cycleOriginalNumber = $"AN-LINEAGE-CO-{suffix}";
        var cycleMiddleNumber = $"AN-LINEAGE-CM-{suffix}";
        var cycleCurrentNumber = $"AN-LINEAGE-CC-{suffix}";
        await InsertFinalizedInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, actorId, cycleOriginalNumber, new(2026, 12, 21), 1);
        var cycleOriginalId = await GuidScalarAsync(admin, "select id from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and document_number=$3", Tenant.Value, LegalEntityId, cycleOriginalNumber);
        var cycleMiddleId = await InsertDraftInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, cycleMiddleNumber, new(2026, 12, 21), "CreditNote");
        var cycleCurrentId = await InsertDraftInvoiceAsync(admin, Tenant.Value, LegalEntityId, partyId, productId, uomId, cycleCurrentNumber, new(2026, 12, 21), "CreditNote");
        await InsertInvoiceRelationshipAsync(admin, Tenant.Value, LegalEntityId, cycleMiddleId, cycleOriginalId);
        await InsertInvoiceRelationshipAsync(admin, Tenant.Value, LegalEntityId, cycleCurrentId, cycleMiddleId);
        await InsertInvoiceRelationshipAsync(admin, Tenant.Value, LegalEntityId, cycleMiddleId, cycleCurrentId);
        await FinalizeInvoiceAsync(admin, Tenant.Value, LegalEntityId, cycleMiddleId, cycleMiddleNumber, actorId);
        await FinalizeInvoiceAsync(admin, Tenant.Value, LegalEntityId, cycleCurrentId, cycleCurrentNumber, actorId);
        await using var cycleSession = await new InvoicingSalesAnalysisSource(dataSource)
            .BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 21), new(2026, 12, 21), 100, null, "DocumentDate"));
        var cyclePage = await cycleSession.ReadPageAsync(null);
        var cycleItems = cyclePage.Items.Where(item => item.SourceDocumentId == cycleMiddleId || item.SourceDocumentId == cycleCurrentId).ToArray();
        Assert.Equal(2, cycleItems.Length);
        Assert.All(cycleItems, item => Assert.False(item.SourceComplete));
        Assert.Contains("analysis.sales_correction_lineage_unverified", cyclePage.Warnings);
    }

    [Fact]
    public async Task FinalizationAfterReadSessionStartsIsExcludedByTheRepeatableReadSnapshotAndVisibleToFreshSession()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await using var session = await new InvoicingSalesAnalysisSource(dataSource)
            .BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 1), new(2026, 12, 3), 100, null, "DocumentDate"));

        var invoiceId = Guid.CreateVersion7();
        var lineId = Guid.CreateVersion7();
        var partyId = await GuidScalarAsync(admin, "select id from foundation_directory.party order by id limit 1");
        var productId = await GuidScalarAsync(admin, "select id from foundation_catalog.product_variant order by id limit 1");
        var uomId = await GuidScalarAsync(admin, "select id from foundation_catalog.uom order by id limit 1");
        var actorId = await GuidScalarAsync(admin, "select id from platform.identity order by id limit 1");
        var documentNumber = $"AN-F49-{Guid.NewGuid():N}";
        await using var adminConnection = await admin.OpenConnectionAsync();
        await using var adminTransaction = await adminConnection.BeginTransactionAsync();
        await ExecuteInTransactionAsync(adminConnection, adminTransaction, """
            insert into business_invoicing.invoice
            (tenant_id,legal_entity_id,id,direction,document_type,lifecycle_state,party_id,document_date,posting_date,tax_date,currency_code,price_mode,
             document_discount_amount,document_number,net_total,taxable_total,discount_total,charge_total,tax_total,gross_total,rounding_adjustment,
             finalization_key,finalized_at,finalized_by,row_version,created_at,updated_at)
            values($1,$2,$3,'Receivable','Invoice','Draft',$4,$5,$5,$5,'EGP','Exclusive',0,null,null,null,0,0,null,null,null,
                   null,null,null,1,now(),now())
            """, Tenant.Value, LegalEntityId, invoiceId, partyId, new DateOnly(2026, 12, 2));
        await ExecuteInTransactionAsync(adminConnection, adminTransaction, """
            insert into business_invoicing.invoice_line
            (tenant_id,legal_entity_id,invoice_id,id,sequence,product_variant_id,unit_of_measure_id,unit_code_snapshot,description,quantity,line_discount,line_net_total,line_tax_total,line_gross_total)
            values($1,$2,$3,$4,1,$5,$6,'EA','F49 snapshot boundary',1,0,37.50,0,37.50)
            """, Tenant.Value, LegalEntityId, invoiceId, lineId, productId, uomId);
        await ExecuteInTransactionAsync(adminConnection, adminTransaction, """
            update business_invoicing.invoice
               set lifecycle_state='Finalized',document_number=$3,net_total=37.50,taxable_total=37.50,
                   tax_total=0,gross_total=37.50,finalization_key=$4,finalized_at=now(),finalized_by=$5,updated_at=now()
             where tenant_id=$1 and legal_entity_id=$2 and id=$6
            """, Tenant.Value, LegalEntityId, documentNumber, $"analysis-f49-{invoiceId:D}", actorId, invoiceId);
        await adminTransaction.CommitAsync();

        var items = new List<CommercialSalesFact>();
        string? cursor = null;
        do
        {
            var page = await session.ReadPageAsync(cursor);
            items.AddRange(page.Items);
            cursor = page.NextCursor;
            if (page.Complete) break;
        } while (true);
        Assert.DoesNotContain(items, item => item.SourceDocumentId == invoiceId);

        await using var freshSession = await new InvoicingSalesAnalysisSource(dataSource)
            .BeginReadSessionAsync(Tenant, new(LegalEntityId, null, new(2026, 12, 1), new(2026, 12, 3), 100, null, "DocumentDate"));
        var freshItems = new List<CommercialSalesFact>();
        string? freshCursor = null;
        do
        {
            var page = await freshSession.ReadPageAsync(freshCursor);
            freshItems.AddRange(page.Items);
            freshCursor = page.NextCursor;
            if (page.Complete) break;
        } while (true);
        Assert.Contains(freshItems, item => item.SourceDocumentId == invoiceId && item.SourceLineId == lineId);
    }

    [Fact]
    public async Task ClaimSchedulerGivesQueuedTenantsAFairWorkerTurn()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        var prefix = $"integration-fairness-{Guid.NewGuid():N}";
        await CleanupTestRowsAsync(admin);

        var atlasFirst = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"{prefix}-atlas-1", 3);
        var atlasSecond = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"{prefix}-atlas-2", 3);
        var deltaFirst = await CreateQueuedRunAsync(dataSource, OtherTenant, OtherLegalEntityId, $"{prefix}-delta-1", 3);
        var atlasFirstJobId = await GetJobIdAsync(dataSource, Tenant, atlasFirst);
        var deltaFirstJobId = await GetJobIdAsync(dataSource, OtherTenant, deltaFirst);
        var repository = new AnalysisRepository(dataSource);

        var claims = await Task.WhenAll(
            repository.ClaimNextJobAsync("analysis-test-fairness-a", TimeSpan.FromMinutes(2), default),
            repository.ClaimNextJobAsync("analysis-test-fairness-b", TimeSpan.FromMinutes(2), default));
        Assert.All(claims, Assert.NotNull);
        Assert.Equal(
            new[] { OtherTenant.Value, Tenant.Value },
            claims.Select(claim => claim!.TenantId).OrderBy(tenantId => tenantId).ToArray());
        Assert.Equal(
            new[] { atlasFirstJobId, deltaFirstJobId },
            claims.Select(claim => claim!.JobId).OrderBy(jobId => jobId).ToArray());

        await DeleteRunAsync(admin, Tenant, atlasFirst);
        await DeleteRunAsync(admin, Tenant, atlasSecond);
        await DeleteRunAsync(admin, OtherTenant, deltaFirst);
    }

    [Fact]
    public async Task ConcurrentDuplicateSubmissionsCreateOneDurableRun()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var definitionId = await repository.EnsureDefinitionAsync(Tenant, default);
        var request = new CreateAnalysisRunRequest(LegalEntityId, null, null, null, DateOnly.FromDateTime(DateTime.UtcNow), 25);
        var key = $"integration-concurrent-{Guid.NewGuid():N}";
        var hash = AnalysisRepository.Hash(request);
        var actor = Guid.CreateVersion7();
        var membership = Guid.CreateVersion7();

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => repository.CreateRunAsync(
            Tenant, request, key, hash, definitionId, actor, membership, default)));

        Assert.Single(results.Select(result => result.RunId).Distinct());
        Assert.Equal(1, results.Count(result => !result.Existing));
        Assert.Equal(1, results.Count(result => result.Existing));
        await DeleteRunAsync(admin, results[0].RunId);
    }

    [Fact]
    public async Task ConcurrentEquivalentInventoryRequestsWithDifferentKeysShareAndRecoverOneIntent()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var definitionId = await repository.EnsureDefinitionAsync(Tenant, InventoryIntelligenceAnalyzer.Code, default);
        var request = new CreateAnalysisRunRequest(LegalEntityId, null, null, DateOnly.FromDateTime(DateTime.UtcNow), null, 25,
            Code: InventoryIntelligenceAnalyzer.Code, ExpiryHorizonDays: 30);
        var actor = Guid.CreateVersion7();
        var membership = Guid.CreateVersion7();
        var firstKey = $"integration-inventory-intent-a-{Guid.NewGuid():N}";
        var secondKey = $"integration-inventory-intent-b-{Guid.NewGuid():N}";
        var hash = AnalysisRepository.Hash(request);

        var concurrent = await Task.WhenAll(
            repository.CreateRunAsync(Tenant, request, firstKey, hash, definitionId, actor, membership, default),
            repository.CreateRunAsync(Tenant, request, secondKey, hash, definitionId, actor, membership, default));

        Assert.Single(concurrent.Select(result => result.RunId).Distinct());
        Assert.Single(concurrent, result => !result.Existing);
        Assert.Single(concurrent, result => result.Existing);
        var replay = await repository.CreateRunAsync(Tenant, request, secondKey, hash, definitionId, actor, membership, default);
        Assert.True(replay.Existing);
        Assert.Equal(concurrent[0].RunId, replay.RunId);

        await ExecuteAdminAsync(admin, "update business_analysis.analysis_run set status='Completed',completed_at=now() where tenant_id=$1 and id=$2", Tenant.Value, concurrent[0].RunId);
        var intentionalRefresh = await repository.CreateRunAsync(Tenant, request, $"integration-inventory-intent-new-{Guid.NewGuid():N}", hash,
            definitionId, actor, membership, default);
        Assert.False(intentionalRefresh.Existing);
        Assert.NotEqual(concurrent[0].RunId, intentionalRefresh.RunId);

        await DeleteRunAsync(admin, concurrent[0].RunId);
        await DeleteRunAsync(admin, intentionalRefresh.RunId);
    }

    [Fact]
    public async Task IdempotentRetryReturnsAuthoritativeStatusAndAdmissionIsBounded()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var definitionId = await repository.EnsureDefinitionAsync(Tenant, default);
        var request = new CreateAnalysisRunRequest(LegalEntityId, null, null, null, DateOnly.FromDateTime(DateTime.UtcNow), 25);
        var key = $"integration-capacity-{Guid.NewGuid():N}";
        var actor = Guid.CreateVersion7();
        var membership = Guid.CreateVersion7();
        var first = await repository.CreateRunAsync(Tenant, request, key, AnalysisRepository.Hash(request), definitionId, actor, membership, default, maxPendingRuns: 1);

        var queuedRetry = await repository.CreateRunAsync(Tenant, request, key, AnalysisRepository.Hash(request), definitionId, actor, membership, default, maxPendingRuns: 1);
        Assert.True(queuedRetry.Existing);
        Assert.Equal(first.RunId, queuedRetry.RunId);
        Assert.Equal("Queued", queuedRetry.Status);

        var secondRequest = request with { DueBefore = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)) };
        var capacity = await Assert.ThrowsAsync<AnalysisException>(() => repository.CreateRunAsync(Tenant, secondRequest, $"integration-capacity-second-{Guid.NewGuid():N}", AnalysisRepository.Hash(secondRequest), definitionId, Guid.CreateVersion7(), Guid.CreateVersion7(), default, maxPendingRuns: 1));
        Assert.Equal("analysis.admission_capacity", capacity.Code);

        await ExecuteAdminAsync(admin, "update business_analysis.analysis_run set status='Completed', completed_at=now() where tenant_id=$1 and id=$2", Tenant.Value, first.RunId);
        var completedRetry = await repository.CreateRunAsync(Tenant, request, key, AnalysisRepository.Hash(request), definitionId, actor, membership, default, maxPendingRuns: 1);
        Assert.True(completedRetry.Existing);
        Assert.Equal("Completed", completedRetry.Status);

        await DeleteRunAsync(admin, first.RunId);
    }

    [Fact]
    public async Task IdempotencyKeyCannotDiscloseAnotherActorsRun()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var definitionId = await repository.EnsureDefinitionAsync(Tenant, default);
        var request = new CreateAnalysisRunRequest(LegalEntityId, null, null, DateOnly.FromDateTime(DateTime.UtcNow.Date), null, 100);
        var key = $"integration-actor-bound-{Guid.NewGuid():N}";
        var actor = Guid.CreateVersion7(); var membership = Guid.CreateVersion7();
        var otherActor = Guid.CreateVersion7(); var otherMembership = Guid.CreateVersion7();
        var created = await repository.CreateRunAsync(Tenant, request, key, AnalysisRepository.Hash(request), definitionId, actor, membership, default);

        var conflict = await Assert.ThrowsAsync<AnalysisException>(() => repository.CreateRunAsync(Tenant, request, key, AnalysisRepository.Hash(request), definitionId, otherActor, otherMembership, default));
        Assert.Equal("analysis.idempotency_conflict", conflict.Code);
        Assert.DoesNotContain(created.RunId.ToString("D"), conflict.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Queued", conflict.Message, StringComparison.OrdinalIgnoreCase);
        await DeleteRunAsync(admin, created.RunId);
    }

    [Fact]
    public async Task ExistingIdempotentRunCanBeRecoveredWithoutAdmissionCheck()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var definitionId = await repository.EnsureDefinitionAsync(Tenant, default);
        var request = new CreateAnalysisRunRequest(LegalEntityId, null, null, null, DateOnly.FromDateTime(DateTime.UtcNow), 25);
        var key = $"integration-pause-recovery-{Guid.NewGuid():N}";
        var hash = AnalysisRepository.Hash(request);
        var actor = Guid.CreateVersion7();
        var membership = Guid.CreateVersion7();
        var created = await repository.CreateRunAsync(Tenant, request, key, hash, definitionId, actor, membership, default, maxPendingRuns: 1);

        var recovered = await repository.FindExistingRunAsync(Tenant, request, key, hash, actor, membership, default);

        Assert.NotNull(recovered);
        Assert.Equal(created.RunId, recovered.Value.RunId);
        Assert.Equal("Queued", recovered.Value.Status);
        await Assert.ThrowsAsync<AnalysisException>(() => repository.FindExistingRunAsync(Tenant, request, key, hash, Guid.CreateVersion7(), membership, default));
        await DeleteRunAsync(admin, created.RunId);
    }

    [Fact]
    public async Task RuntimeDatabasePrivilegesDoNotExposeAnalysisJobFunctionsToPublic()
    {
        await using var admin = CreateAdminDataSource();
        Assert.False(await AdminBooleanAsync(admin, "select has_function_privilege('public', 'business_analysis.claim_next_job(text, interval)', 'EXECUTE')"));
        Assert.False(await AdminBooleanAsync(admin, "select has_function_privilege('public', 'business_analysis.renew_job_lease(uuid, uuid, uuid, interval)', 'EXECUTE')"));
        Assert.True(await AdminBooleanAsync(admin, "select has_function_privilege('erp_app', 'business_analysis.claim_next_job(text, interval)', 'EXECUTE')"));
        Assert.False(await AdminBooleanAsync(admin, "select has_schema_privilege('erp_app', 'business_analysis', 'CREATE')"));
    }

    [Fact]
    public async Task LeaseRenewalAndFencingPreventStalePublication()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var runId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);
        var first = await repository.ClaimNextJobAsync("analysis-test-a", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(first);
        Assert.True(await repository.RenewLeaseAsync(first, TimeSpan.FromSeconds(30), default));
        await ExpireLeaseAsync(dataSource, first.JobId);
        var second = await repository.ClaimNextJobAsync("analysis-test-b", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(second);
        Assert.NotEqual(first.LeaseId, second.LeaseId);

        var work = new AnalysisWorkResult(
            new(runId, "collections-hygiene", 3, DateOnly.FromDateTime(DateTime.UtcNow), [], [], [], "test", DateTimeOffset.UtcNow),
            [], []);
        var error = await Assert.ThrowsAsync<AnalysisException>(() => repository.SaveWorkAsync(Tenant, first, work, "test", default));
        Assert.Equal("analysis.lease_lost", error.Code);
        Assert.Equal(0, await CountAsync(dataSource, "select count(*) from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", Tenant.Value, runId));
        await DeleteRunAsync(admin, runId);
    }

    [Fact]
    public async Task RetryableFailureHonorsTheJobRetryBudgetAndFailsTheRun()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var runId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 1);
        var claim = await repository.ClaimNextJobAsync("analysis-test-failure", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(claim);
        await repository.MarkFailedAsync(Tenant, claim, "analysis.source_unavailable", "test source outage", retryable: true, default);

        Assert.Equal("Failed", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", Tenant.Value, runId));
        Assert.Equal("Failed", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_job where tenant_id=$1 and id=$2", Tenant.Value, claim.JobId));
        await DeleteRunAsync(admin, runId);
    }

    [Fact]
    public async Task ConcurrentWorkersOnlyOneCanLeaseTheSameQueuedJob()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var runId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);

        var claims = await Task.WhenAll(
            repository.ClaimNextJobAsync("analysis-test-concurrent-a", TimeSpan.FromSeconds(30), default),
            repository.ClaimNextJobAsync("analysis-test-concurrent-b", TimeSpan.FromSeconds(30), default));

        Assert.Single(claims, claim => claim is not null);
        Assert.Single(claims, claim => claim is null);
        await DeleteRunAsync(admin, runId);
    }

    [Fact]
    public async Task CancellationPreventsClaimAndPublishesNoPartialResult()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var queuedRunId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);

        Assert.True(await repository.CancelAsync(Tenant, queuedRunId, default));
        Assert.Null(await repository.ClaimNextJobAsync("analysis-test-cancel-queued", TimeSpan.FromSeconds(30), default));
        Assert.Equal("Cancelled", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", Tenant.Value, queuedRunId));
        Assert.Equal(0, await CountAsync(dataSource, "select count(*) from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", Tenant.Value, queuedRunId));
        await DeleteRunAsync(admin, queuedRunId);

        var runningRunId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);
        var claim = await repository.ClaimNextJobAsync("analysis-test-cancel-running", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(claim);
        Assert.True(await repository.CancelAsync(Tenant, runningRunId, default));
        var work = new AnalysisWorkResult(
            new(runningRunId, "collections-hygiene", 3, DateOnly.FromDateTime(DateTime.UtcNow), [], [], [], "test", DateTimeOffset.UtcNow),
            [], []);
        var error = await Assert.ThrowsAsync<AnalysisException>(() => repository.SaveWorkAsync(Tenant, claim!, work, "test", default));
        Assert.Equal("analysis.cancelled", error.Code);
        await repository.MarkCancelledAsync(claim!, default);
        Assert.Equal("Cancelled", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", Tenant.Value, runningRunId));
        Assert.Equal(0, await CountAsync(dataSource, "select count(*) from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", Tenant.Value, runningRunId));
        await DeleteRunAsync(admin, runningRunId);
    }

    [Fact]
    public async Task PermanentFailureDoesNotRequeueOrPublishAResult()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var runId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);
        var claim = await repository.ClaimNextJobAsync("analysis-test-permanent-failure", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(claim);

        await repository.MarkFailedAsync(Tenant, claim!, "analysis.source_invalid", "permanent source error", retryable: false, default);

        Assert.Equal("Failed", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", Tenant.Value, runId));
        Assert.Equal("Failed", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_job where tenant_id=$1 and id=$2", Tenant.Value, claim!.JobId));
        Assert.Null(await repository.ClaimNextJobAsync("analysis-test-permanent-retry", TimeSpan.FromSeconds(30), default));
        Assert.Equal(0, await CountAsync(dataSource, "select count(*) from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", Tenant.Value, runId));
        await DeleteRunAsync(admin, runId);
    }

    [Fact]
    public async Task RecommendationWithoutPersistedEvidenceCannotBePublished()
    {
        await using var dataSource = CreateRuntimeDataSource();
        await using var admin = CreateAdminDataSource();
        await CleanupTestRowsAsync(admin);
        var repository = new AnalysisRepository(dataSource);
        var runId = await CreateQueuedRunAsync(dataSource, Tenant, LegalEntityId, $"integration-direct-{Guid.NewGuid():N}", 3);
        var claim = await repository.ClaimNextJobAsync("analysis-test-evidence-fence", TimeSpan.FromSeconds(30), default);
        Assert.NotNull(claim);
        var recommendation = new AnalysisRecommendationDto(
            Guid.CreateVersion7(), "OVERDUE_HIGH_BALANCE", "Open", "High", "شركة النور", "اختبار", 1,
            Guid.CreateVersion7(), "INV-MISSING", "EGP", 2000, 1, "High", "Complete", ["Invoice|missing"], "Test");
        var work = new AnalysisWorkResult(
            new(runId, "collections-hygiene", 3, DateOnly.FromDateTime(DateTime.UtcNow), [], [], [], "test", DateTimeOffset.UtcNow),
            [], [recommendation]);

        var error = await Assert.ThrowsAsync<AnalysisException>(() => repository.SaveWorkAsync(Tenant, claim!, work, "test", default));

        Assert.Equal("analysis.recommendation_evidence_missing", error.Code);
        Assert.Equal(0, await CountAsync(dataSource, "select count(*) from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", Tenant.Value, runId));
        Assert.Equal("Running", await StringScalarAsync(dataSource, "select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", Tenant.Value, runId));
        await DeleteRunAsync(admin, runId);
    }

    private static NpgsqlDataSource CreateRuntimeDataSource()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_ANALYSIS_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString)) throw SkipException.ForSkip("Set TODIR_ANALYSIS_TEST_CONNECTION to a migrated disposable database.");
        return NpgsqlDataSource.Create(connectionString);
    }

    private static NpgsqlDataSource CreateAdminDataSource()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_ANALYSIS_ADMIN_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString)) throw SkipException.ForSkip("Set TODIR_ANALYSIS_ADMIN_CONNECTION for integration cleanup.");
        return NpgsqlDataSource.Create(connectionString);
    }

    private static async Task<Guid> CreateQueuedRunAsync(NpgsqlDataSource dataSource, TenantId tenant, Guid legalEntityId, string idempotencyKey, int maxAttempts)
    {
        var runId = Guid.CreateVersion7(); var jobId = Guid.CreateVersion7(); var definitionId = await new AnalysisRepository(dataSource).EnsureDefinitionAsync(tenant, default); var now = DateTimeOffset.UtcNow;
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { scope.Parameters.AddWithValue(tenant.Value.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using (var run = new NpgsqlCommand("insert into business_analysis.analysis_run(tenant_id,legal_entity_id,id,definition_id,requested_by,requested_by_membership,idempotency_key,request_hash,filter_snapshot,status,requested_at) values($1,$2,$3,$4,$5,$6,$7,$8,'{}'::jsonb,'Queued',$9)", connection, transaction))
        {
            Add(run, tenant.Value, legalEntityId, runId, definitionId, Guid.CreateVersion7(), Guid.CreateVersion7(), idempotencyKey, new string('a', 64), now); await run.ExecuteNonQueryAsync();
        }
        await using (var job = new NpgsqlCommand("insert into business_analysis.analysis_job(tenant_id,legal_entity_id,id,run_id,max_attempts,next_attempt_at,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$6,$6)", connection, transaction)) { Add(job, tenant.Value, legalEntityId, jobId, runId, maxAttempts, now); await job.ExecuteNonQueryAsync(); }
        await transaction.CommitAsync();
        return runId;
    }

    private static async Task<Guid> GetJobIdAsync(NpgsqlDataSource dataSource, TenantId tenant, Guid runId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { scope.Parameters.AddWithValue(tenant.Value.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("select id from business_analysis.analysis_job where tenant_id=$1 and run_id=$2", connection, transaction);
        Add(command, tenant.Value, runId);
        var value = await command.ExecuteScalarAsync();
        await transaction.CommitAsync();
        return (Guid)value!;
    }

    private static async Task ExpireLeaseAsync(NpgsqlDataSource dataSource, Guid jobId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { scope.Parameters.AddWithValue(Tenant.Value.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using (var command = new NpgsqlCommand("update business_analysis.analysis_job set lease_until=now()-interval '1 second' where tenant_id=$1 and id=$2", connection, transaction)) { Add(command, Tenant.Value, jobId); await command.ExecuteNonQueryAsync(); }
        await transaction.CommitAsync();
    }

    private static async Task DeleteRunAsync(NpgsqlDataSource dataSource, Guid runId) => await DeleteRunAsync(dataSource, Tenant, runId);

    private static async Task DeleteRunAsync(NpgsqlDataSource dataSource, TenantId tenant, Guid runId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { scope.Parameters.AddWithValue(tenant.Value.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using (var attempts = new NpgsqlCommand("delete from business_analysis.analysis_job_attempt where tenant_id=$1 and job_id in (select id from business_analysis.analysis_job where tenant_id=$1 and run_id=$2)", connection, transaction)) { Add(attempts, tenant.Value, runId); await attempts.ExecuteNonQueryAsync(); }
        await using (var jobs = new NpgsqlCommand("delete from business_analysis.analysis_job where tenant_id=$1 and run_id=$2", connection, transaction)) { Add(jobs, tenant.Value, runId); await jobs.ExecuteNonQueryAsync(); }
        await using (var runs = new NpgsqlCommand("delete from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction)) { Add(runs, tenant.Value, runId); await runs.ExecuteNonQueryAsync(); }
        await transaction.CommitAsync();
    }

    private static async Task<long> CountAsync(NpgsqlDataSource dataSource, string sql, params object[] values) => Convert.ToInt64(await ExecuteScalarAsync(dataSource, sql, values), System.Globalization.CultureInfo.InvariantCulture);
    private static async Task<string?> StringScalarAsync(NpgsqlDataSource dataSource, string sql, params object[] values) => (string?)await ExecuteScalarAsync(dataSource, sql, values);
    private static async Task<bool> AdminBooleanAsync(NpgsqlDataSource dataSource, string sql)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }
    private static async Task<Guid> GuidScalarAsync(NpgsqlDataSource dataSource, string sql, params object[] values)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        Add(command, values);
        return (Guid)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException($"Expected UUID for {sql}"));
    }
    private static async Task<HashSet<Guid>> GuidSetAsync(NpgsqlDataSource dataSource, string sql, params object[] values)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        Add(command, values);
        await using var reader = await command.ExecuteReaderAsync();
        var result = new HashSet<Guid>();
        while (await reader.ReadAsync()) result.Add(reader.GetGuid(0));
        return result;
    }

    // This fixture is intentionally committed. The test database is disposable and is dropped by the local acceptance harness;
    // deleting a finalized invoice would violate the immutable accounting lifecycle that this test is proving.
    private static async Task<IReadOnlyList<Guid>> InsertFinalizedInvoiceAsync(
        NpgsqlDataSource admin,
        Guid tenantId,
        Guid legalEntityId,
        Guid partyId,
        Guid productId,
        Guid uomId,
        Guid actorId,
        string documentNumber,
        DateOnly documentDate,
        int lineCount,
        string documentType = "Invoice")
    {
        var invoiceId = Guid.CreateVersion7();
        var lineIds = Enumerable.Range(1, lineCount).Select(_ => Guid.CreateVersion7()).ToArray();
        await using var connection = await admin.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteInTransactionAsync(connection, transaction, """
            insert into business_invoicing.invoice
            (tenant_id,legal_entity_id,id,direction,document_type,lifecycle_state,party_id,document_date,posting_date,tax_date,currency_code,price_mode,
             document_discount_amount,document_number,net_total,taxable_total,discount_total,charge_total,tax_total,gross_total,rounding_adjustment,
             finalization_key,finalized_at,finalized_by,row_version,created_at,updated_at)
            values($1,$2,$3,'Receivable',$6,'Draft',$4,$5,$5,$5,'EGP','Exclusive',0,null,null,null,0,0,null,null,null,
                   null,null,null,1,now(),now())
            """, tenantId, legalEntityId, invoiceId, partyId, documentDate, documentType);
        for (var index = 0; index < lineIds.Length; index++)
        {
            await ExecuteInTransactionAsync(connection, transaction, """
                insert into business_invoicing.invoice_line
                (tenant_id,legal_entity_id,invoice_id,id,sequence,product_variant_id,unit_of_measure_id,unit_code_snapshot,description,quantity,line_discount,line_net_total,line_tax_total,line_gross_total)
                values($1,$2,$3,$4,$5,$6,$7,'EA','Deterministic multiline cursor fixture',1,0,$8,0,$8)
                """, tenantId, legalEntityId, invoiceId, lineIds[index], index + 1, productId, uomId, 10m + index);
        }
        await ExecuteInTransactionAsync(connection, transaction, """
            update business_invoicing.invoice
               set lifecycle_state='Finalized',document_number=$3,net_total=$4,taxable_total=$4,
                   tax_total=0,gross_total=$4,finalization_key=$5,finalized_at=now(),finalized_by=$6,updated_at=now()
             where tenant_id=$1 and legal_entity_id=$2 and id=$7
            """, tenantId, legalEntityId, documentNumber, lineIds.Length * 10m + (lineIds.Length * (lineIds.Length - 1) / 2m), $"analysis-cursor-{invoiceId:D}", actorId, invoiceId);
        await transaction.CommitAsync();
        return lineIds;
    }

    private static async Task<Guid> InsertFinalizedInvoiceWithRoundingAsync(
        NpgsqlDataSource admin,
        Guid tenantId,
        Guid legalEntityId,
        Guid partyId,
        Guid productId,
        Guid uomId,
        Guid actorId,
        DateOnly documentDate)
    {
        var invoiceId = Guid.CreateVersion7();
        var lineIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };
        await using var connection = await admin.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteInTransactionAsync(connection, transaction, """
            insert into business_invoicing.invoice
            (tenant_id,legal_entity_id,id,direction,document_type,lifecycle_state,party_id,document_date,posting_date,tax_date,currency_code,price_mode,
             document_discount_amount,document_number,net_total,taxable_total,discount_total,charge_total,tax_total,gross_total,rounding_adjustment,
             finalization_key,finalized_at,finalized_by,row_version,created_at,updated_at)
            values($1,$2,$3,'Receivable','Invoice','Draft',$4,$5,$5,$5,'EGP','Exclusive',0,null,null,null,0,0,null,null,null,
                   null,null,null,1,now(),now())
            """, tenantId, legalEntityId, invoiceId, partyId, documentDate);
        for (var index = 0; index < lineIds.Length; index++)
            await ExecuteInTransactionAsync(connection, transaction, """
                insert into business_invoicing.invoice_line
                (tenant_id,legal_entity_id,invoice_id,id,sequence,product_variant_id,unit_of_measure_id,unit_code_snapshot,description,quantity,line_discount,line_net_total,line_tax_total,line_gross_total)
                values($1,$2,$3,$4,$5,$6,$7,'EA','Declared rounding residual fixture',1,0,5,0,5)
                """, tenantId, legalEntityId, invoiceId, lineIds[index], index + 1, productId, uomId);
        await ExecuteInTransactionAsync(connection, transaction, """
            update business_invoicing.invoice
               set lifecycle_state='Finalized',document_number=$3,net_total=10.01,taxable_total=10.01,
                   tax_total=0,gross_total=10.01,rounding_adjustment=0.01,finalization_key=$4,finalized_at=now(),finalized_by=$5,updated_at=now()
             where tenant_id=$1 and legal_entity_id=$2 and id=$6
            """, tenantId, legalEntityId, $"AN-ROUND-{invoiceId:N}", $"analysis-rounding-{invoiceId:D}", actorId, invoiceId);
        await transaction.CommitAsync();
        return invoiceId;
    }

    private static async Task<Guid> InsertDraftInvoiceAsync(
        NpgsqlDataSource admin,
        Guid tenantId,
        Guid legalEntityId,
        Guid partyId,
        Guid productId,
        Guid uomId,
        string documentNumber,
        DateOnly documentDate,
        string documentType)
    {
        var invoiceId = Guid.CreateVersion7();
        var lineId = Guid.CreateVersion7();
        await using var connection = await admin.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteInTransactionAsync(connection, transaction, """
            insert into business_invoicing.invoice
            (tenant_id,legal_entity_id,id,direction,document_type,lifecycle_state,party_id,document_date,posting_date,tax_date,currency_code,price_mode,
             document_discount_amount,document_number,net_total,taxable_total,discount_total,charge_total,tax_total,gross_total,rounding_adjustment,
             finalization_key,finalized_at,finalized_by,row_version,created_at,updated_at)
            values($1,$2,$3,'Receivable',$6,'Draft',$4,$5,$5,$5,'EGP','Exclusive',0,null,null,null,0,0,null,null,null,
                   null,null,null,1,now(),now())
            """, tenantId, legalEntityId, invoiceId, partyId, documentDate, documentType);
        await ExecuteInTransactionAsync(connection, transaction, """
            insert into business_invoicing.invoice_line
            (tenant_id,legal_entity_id,invoice_id,id,sequence,product_variant_id,unit_of_measure_id,unit_code_snapshot,description,quantity,line_discount,line_net_total,line_tax_total,line_gross_total)
            values($1,$2,$3,$4,1,$5,$6,'EA','Correction lineage fixture',1,0,10,0,10)
            """, tenantId, legalEntityId, invoiceId, lineId, productId, uomId);
        await transaction.CommitAsync();
        return invoiceId;
    }

    private static async Task InsertInvoiceRelationshipAsync(NpgsqlDataSource admin, Guid tenantId, Guid legalEntityId, Guid invoiceId, Guid relatedInvoiceId)
        => await ExecuteAdminAsync(admin, "insert into business_invoicing.invoice_relationship(tenant_id,legal_entity_id,invoice_id,related_invoice_id,relationship_type,amount,reason,created_at) values($1,$2,$3,$4,'Credits',10,'correction lineage fixture',now())", tenantId, legalEntityId, invoiceId, relatedInvoiceId);

    private static async Task FinalizeInvoiceAsync(NpgsqlDataSource admin, Guid tenantId, Guid legalEntityId, Guid invoiceId, string documentNumber, Guid actorId)
        => await ExecuteAdminAsync(admin, "update business_invoicing.invoice set lifecycle_state='Finalized',document_number=$3,net_total=10,taxable_total=10,tax_total=0,gross_total=10,finalization_key=$4,finalized_at=now(),finalized_by=$5,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$6", tenantId, legalEntityId, documentNumber, $"analysis-lineage-{invoiceId:D}", actorId, invoiceId);

    private static async Task ExecuteInTransactionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, values);
        await command.ExecuteNonQueryAsync();
    }
    private static async Task ExecuteAdminAsync(NpgsqlDataSource dataSource, string sql, params object[] values)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        Add(command, values);
        await command.ExecuteNonQueryAsync();
    }
    private static async Task<object?> ExecuteScalarAsync(NpgsqlDataSource dataSource, string sql, object[] values)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { scope.Parameters.AddWithValue(Tenant.Value.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand(sql, connection, transaction); Add(command, values); var value = await command.ExecuteScalarAsync(); await transaction.CommitAsync(); return value;
    }
    private static void Add(NpgsqlCommand command, params object[] values) { foreach (var value in values) command.Parameters.AddWithValue(value); }

    private static async Task CleanupTestRowsAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var attempts = new NpgsqlCommand("delete from business_analysis.analysis_job_attempt where tenant_id=$1 and job_id in (select j.id from business_analysis.analysis_job j join business_analysis.analysis_run r on r.tenant_id=j.tenant_id and r.id=j.run_id where r.tenant_id=$1 and r.idempotency_key like 'integration-%')", connection, transaction)) { Add(attempts, Tenant.Value); await attempts.ExecuteNonQueryAsync(); }
        await using (var jobs = new NpgsqlCommand("delete from business_analysis.analysis_job where tenant_id=$1 and run_id in (select r.id from business_analysis.analysis_run r where r.tenant_id=$1 and r.idempotency_key like 'integration-%')", connection, transaction)) { Add(jobs, Tenant.Value); await jobs.ExecuteNonQueryAsync(); }
        await using (var runs = new NpgsqlCommand("delete from business_analysis.analysis_run where tenant_id=$1 and idempotency_key like 'integration-%'", connection, transaction)) { Add(runs, Tenant.Value); await runs.ExecuteNonQueryAsync(); }
        await transaction.CommitAsync();
    }

}

[CollectionDefinition("analysis-postgres", DisableParallelization = true)]
public sealed class AnalysisPostgresCollectionDefinition { }
