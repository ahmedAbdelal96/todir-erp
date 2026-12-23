using Core.Transactions;
using Modules.Subledger.Entities;
using Modules.Subledger.Repositories;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Contracts.Directory;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Subledger.Tests;

public sealed class SubledgerCollectionsAnalysisConsistencyTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly TenantId OtherTenant = new(Guid.Parse("3f93b180-d6a9-3e50-9c92-6be0607e96eb"));
    private static readonly Guid LegalEntityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly Guid OtherLegalEntityId = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");

    [Fact]
    public async Task RepeatableReadSessionKeepsPagesConsistentAcrossInsertSettlementAndReversal()
    {
        await using var runtime = CreateDataSource("TODIR_SUBLEDGER_TEST_CONNECTION", "TODIR_ANALYSIS_TEST_CONNECTION");
        await using var admin = CreateDataSource("TODIR_SUBLEDGER_ADMIN_CONNECTION", "TODIR_ANALYSIS_ADMIN_CONNECTION");
        var repository = new SubledgerRepository(runtime, new NpgsqlTransactionCoordinator(runtime), TimeProvider.System);
        var partyId = Guid.CreateVersion7();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var suffix = Guid.NewGuid().ToString("N");
        var initialIds = new[]
        {
            await CreateItem(repository, Tenant, partyId, $"SNAP-{suffix}-1", today, 100m),
            await CreateItem(repository, Tenant, partyId, $"SNAP-{suffix}-2", today, 200m),
            await CreateItem(repository, Tenant, partyId, $"SNAP-{suffix}-3", today, 300m)
        };

        var directory = new ControlledDirectory(partyId, "شركة قبل القراءة");
        var source = new SubledgerCollectionsAnalysisSource(runtime, directory);
        await using var session = await source.BeginReadSessionAsync(Tenant, new(LegalEntityId, null, [partyId], today, 1, null, null));
        var first = await session.ReadPageAsync(null);
        Assert.NotNull(first.NextCursor);
        Assert.Equal(0, directory.ReadCount);

        var mutatedId = initialIds.First(id => id != first.Items[0].SourceItemId);
        await SetOpenItemStateAsync(admin, Tenant, mutatedId, open: false, amount: 0m, rowVersion: 2);
        await SetOpenItemStateAsync(admin, Tenant, mutatedId, open: true, amount: 200m, rowVersion: 3);
        var insertedId = await CreateItem(repository, Tenant, partyId, $"SNAP-{suffix}-inserted", today, 900m);
        await CreateItem(repository, OtherTenant, Guid.CreateVersion7(), $"SNAP-{suffix}-other-tenant", today, 700m, OtherLegalEntityId);

        var second = await session.ReadPageAsync(first.NextCursor);
        var third = await session.ReadPageAsync(second.NextCursor);
        var observed = first.Items.Concat(second.Items).Concat(third.Items).ToArray();
        Assert.Equal(initialIds.OrderBy(id => id), observed.Select(item => item.SourceItemId).OrderBy(id => id));
        Assert.DoesNotContain(observed, item => item.SourceItemId == insertedId);
        Assert.Equal(200m, observed.Single(item => item.SourceItemId == mutatedId).OpenBaseAmount);
        Assert.All(observed, item => Assert.Equal(LegalEntityId, item.LegalEntityId));
        Assert.All(observed, _ => Assert.Equal(session.SourceWatermark, second.SourceWatermark));
        Assert.Equal(session.SourceWatermark, third.SourceWatermark);

        var identity = await session.ReadVisiblePartyDisplayNamesAsync([partyId]);
        Assert.Equal(1, directory.ReadCount);
        Assert.Equal("شركة قبل القراءة", identity.Names[partyId]);
        Assert.NotEqual("test-snapshot", session.SourceSnapshotId);

        await using var cancelledSession = await source.BeginReadSessionAsync(Tenant, new(LegalEntityId, null, [partyId], today, 1, null, null));
        var cancelledFirst = await cancelledSession.ReadPageAsync(null);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledSession.ReadPageAsync(cancelledFirst.NextCursor, cancellation.Token));
    }

    private static async Task<Guid> CreateItem(SubledgerRepository repository, TenantId tenant, Guid partyId, string reference, DateOnly date, decimal amount, Guid? entityId = null)
    {
        var snapshot = new OpenItemSnapshotContract(reference, null, reference, date, date, date, "EGP", amount.ToString(System.Globalization.CultureInfo.InvariantCulture), "EGP", amount.ToString(System.Globalization.CultureInfo.InvariantCulture), "Receivable", "RECEIVABLE-CONTROL", "RECEIVABLE-CONFIG-V1", null, 1);
        return (await repository.CreateOpenItemsAsync(tenant, new LegalEntityId(entityId ?? LegalEntityId), partyId, SubledgerDirection.Receivable, OpenItemPolarity.Debit, "Invoice", [snapshot], default)).Single();
    }

    private static async Task SetOpenItemStateAsync(NpgsqlDataSource admin, TenantId tenant, Guid itemId, bool open, decimal amount, long rowVersion)
    {
        await using var connection = await admin.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("update finance_subledger.party_open_item set open_transaction_amount=$4,settled_transaction_amount=original_transaction_amount-$4,open_base_carrying_amount=$4,settled_base_carrying_amount=original_base_amount-$4,status=$5,is_open=$6,closed_at=case when $6 then null else now() end,row_version=$7 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(LegalEntityId); command.Parameters.AddWithValue(itemId); command.Parameters.AddWithValue(amount); command.Parameters.AddWithValue(open ? "Open" : "Settled"); command.Parameters.AddWithValue(open); command.Parameters.AddWithValue(rowVersion);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private static NpgsqlDataSource CreateDataSource(params string[] names)
    {
        var connectionString = names.Select(Environment.GetEnvironmentVariable).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException($"Set {string.Join(" or ", names)} to a migrated disposable database.");
        return NpgsqlDataSource.Create(connectionString);
    }

    private sealed class ControlledDirectory(Guid partyId, string displayName) : IDirectoryCapabilities
    {
        public int ReadCount { get; private set; }
        public Task<Shared.Contracts.SetupReadiness.OwnerSetupReadiness> GetSetupReadinessAsync(TenantId tenantId, Guid legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult(new Shared.Contracts.SetupReadiness.OwnerSetupReadiness("directory", "active-parties", legalEntityId, true, 1, []));
        public Task<bool> IsActivePartyAsync(TenantId tenantId, Guid partyId, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<IReadOnlySet<Guid>> FindActivePartiesAsync(TenantId tenantId, IReadOnlyCollection<Guid> partyIds, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlySet<Guid>>(partyIds.ToHashSet());
        public Task<IReadOnlyDictionary<Guid, string>> ReadVisiblePartyDisplayNamesAsync(TenantId tenantId, IReadOnlyCollection<Guid> partyIds, Guid legalEntityId, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            return Task.FromResult<IReadOnlyDictionary<Guid, string>>(partyIds.Contains(partyId) ? new Dictionary<Guid, string> { [partyId] = displayName } : new Dictionary<Guid, string>());
        }
        public Task<InvoicePartySnapshotContract?> ReadInvoiceSnapshotAsync(TenantId tenantId, Guid partyId, Guid legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<InvoicePartySnapshotContract?>(null);
    }
}
