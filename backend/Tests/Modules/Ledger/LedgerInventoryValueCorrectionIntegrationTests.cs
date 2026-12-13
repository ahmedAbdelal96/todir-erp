using Core.Services;
using Core.Transactions;
using Modules.Ledger.Entities;
using Modules.Ledger.Repositories;
using Modules.Ledger.Services;
using Npgsql;
using Shared.Contracts.Ledger;
using Xunit;

namespace Modules.Ledger.Tests;

public sealed class LedgerInventoryValueCorrectionIntegrationTests
{
    private static readonly DateOnly PostingDate = new(2026, 1, 15);

    [Fact]
    public async Task ValueOnlyCorrectionsPostBothSignsAndReplayByStableCorrectionIdentity()
    {
        var dataSource = NpgsqlDataSource.Create(LedgerTestSupport.RequireConnection());
        await using (dataSource)
        {
            var tenant = LedgerTestSupport.AtlasTenant;
            var capability = new LedgerTransactionCapability(LedgerTestSupport.CreateRepository(dataSource));
            var coordinator = new NpgsqlTransactionCoordinator(dataSource);

            foreach (var (signedAmount, counterpartRole) in new[]
            {
                (125.50m, "InventoryAdjustmentGain"),
                (-37.25m, "InventoryAdjustmentLoss")
            })
            {
                var correctionId = Guid.CreateVersion7();
                var sourceReference = $"inventory-value-correction:{correctionId:N}";
                var payload = new InventoryValueCorrectionPayload(correctionId, signedAmount, "EGP", signedAmount,
                    "EGP", "GENERAL", $"receipt:{correctionId:N}", $"receipt-line:{correctionId:N}",
                    null, "approved_cost_correction");
                var fact = new AccountingFactEnvelope<IAccountingFactPayload>(Guid.CreateVersion7(), tenant,
                    LedgerTestSupport.AtlasEntity, AccountingFactTypes.InventoryCostAdjustment, 1, "inventory",
                    sourceReference, sourceReference, PostingDate, PostingDate, payload, Guid.CreateVersion7(), Guid.CreateVersion7());

                var first = await coordinator.ExecuteAsync(tenant,
                    (context, ct) => capability.PostInventoryValueCorrectionAsync(context, fact, payload, ct));
                var replayFact = fact with { FactId = Guid.CreateVersion7(), CorrelationId = Guid.CreateVersion7() };
                var replay = await coordinator.ExecuteAsync(tenant,
                    (context, ct) => capability.PostInventoryValueCorrectionAsync(context, replayFact, payload, ct));

                Assert.False(first.AlreadyPosted);
                Assert.True(replay.AlreadyPosted);
                Assert.Equal(first.JournalEntryId, replay.JournalEntryId);

                var changedPayload = payload with
                {
                    SignedAmount = signedAmount + (signedAmount > 0 ? 1m : -1m),
                    SignedBaseAmount = signedAmount + (signedAmount > 0 ? 1m : -1m)
                };
                var conflict = await Assert.ThrowsAsync<LedgerDomainException>(() => coordinator.ExecuteAsync(tenant,
                    (context, ct) => capability.PostInventoryValueCorrectionAsync(context, replayFact, changedPayload, ct)));
                Assert.Equal("ledger.fact_duplicate_conflict", conflict.Code);

                await using var connection = await dataSource.OpenConnectionAsync();
                await LedgerTestSupport.SetTenantAsync(connection, tenant);
                var assetAccount = await GetMappedAccountIdAsync(connection, "InventoryAsset");
                var counterpartAccount = await GetMappedAccountIdAsync(connection, counterpartRole);
                await using var lines = new NpgsqlCommand("""
                    select sequence_no,account_id,transaction_debit,transaction_credit,base_debit,base_credit,line_reference
                    from finance_ledger.journal_entry_line
                    where tenant_id=$1 and legal_entity_id=$2 and journal_entry_id=$3
                    order by sequence_no
                    """, connection);
                lines.Parameters.AddWithValue(tenant.Value); lines.Parameters.AddWithValue(LedgerTestSupport.AtlasEntity.Value);
                lines.Parameters.AddWithValue(first.JournalEntryId);
                await using var reader = await lines.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));
                Assert.Equal(signedAmount > 0 ? assetAccount : counterpartAccount, reader.GetGuid(1));
                Assert.Equal(Math.Abs(signedAmount), reader.GetDecimal(2));
                Assert.Equal(0m, reader.GetDecimal(3));
                Assert.Equal(Math.Abs(signedAmount), reader.GetDecimal(4));
                Assert.Equal(0m, reader.GetDecimal(5));
                Assert.Equal(payload.SourceLineReference, reader.GetString(6));
                Assert.True(await reader.ReadAsync());
                Assert.Equal(2, reader.GetInt32(0));
                Assert.Equal(signedAmount > 0 ? counterpartAccount : assetAccount, reader.GetGuid(1));
                Assert.Equal(0m, reader.GetDecimal(2));
                Assert.Equal(Math.Abs(signedAmount), reader.GetDecimal(3));
                Assert.Equal(0m, reader.GetDecimal(4));
                Assert.Equal(Math.Abs(signedAmount), reader.GetDecimal(5));
                Assert.Equal(payload.SourceLineReference, reader.GetString(6));
                Assert.False(await reader.ReadAsync());
                await reader.CloseAsync();

                await using var factShape = new NpgsqlCommand("""
                    select count(*),bool_or(payload_jsonb ? 'quantity'),bool_or(payload_jsonb ? 'movementId')
                    from finance_ledger.accounting_fact
                    where tenant_id=$1 and legal_entity_id=$2 and source_reference=$3
                    """, connection);
                factShape.Parameters.AddWithValue(tenant.Value); factShape.Parameters.AddWithValue(LedgerTestSupport.AtlasEntity.Value);
                factShape.Parameters.AddWithValue(sourceReference);
                await using var shapeReader = await factShape.ExecuteReaderAsync();
                Assert.True(await shapeReader.ReadAsync());
                Assert.Equal(1L, shapeReader.GetInt64(0));
                Assert.False(shapeReader.GetBoolean(1));
                Assert.False(shapeReader.GetBoolean(2));
            }
        }
    }

    [Fact]
    public async Task ValueOnlyCorrectionWithoutOpenPeriodIsRejectedWithoutPersistingFact()
    {
        var dataSource = NpgsqlDataSource.Create(LedgerTestSupport.RequireConnection());
        await using (dataSource)
        {
            var tenant = LedgerTestSupport.AtlasTenant;
            var capability = new LedgerTransactionCapability(LedgerTestSupport.CreateRepository(dataSource));
            var coordinator = new NpgsqlTransactionCoordinator(dataSource);
            var (fact, payload) = CreateCorrection(new(2099, 1, 15), 42m);

            var exception = await Assert.ThrowsAsync<LedgerDomainException>(() => coordinator.ExecuteAsync(tenant,
                (context, ct) => capability.PostInventoryValueCorrectionAsync(context, fact, payload, ct)));

            Assert.Equal("ledger.period_locked", exception.Code);
            await AssertFactAndEntryAbsentAsync(dataSource, fact);
        }
    }

    [Fact]
    public async Task MissingInventoryAdjustmentRoleMappingRollsBackCorrectionAdmission()
    {
        var dataSource = NpgsqlDataSource.Create(LedgerTestSupport.RequireConnection());
        await using (dataSource)
        {
            var tenant = LedgerTestSupport.AtlasTenant;
            var capability = new LedgerTransactionCapability(LedgerTestSupport.CreateRepository(dataSource));
            var coordinator = new NpgsqlTransactionCoordinator(dataSource);
            var (fact, payload) = CreateCorrection(PostingDate, 42m);

            var exception = await Assert.ThrowsAsync<LedgerDomainException>(() => coordinator.ExecuteAsync(tenant, async (context, ct) =>
            {
                await using var archive = new NpgsqlCommand("""
                    update finance_ledger.account_mapping m set status='Archived'
                    from finance_ledger.account_role r
                    where m.tenant_id=$1 and m.legal_entity_id=$2 and m.role_id=r.id
                      and r.tenant_id=m.tenant_id and r.legal_entity_id=m.legal_entity_id
                      and r.code='InventoryAdjustmentGain'
                    """, context.Connection, context.Transaction);
                archive.Parameters.AddWithValue(tenant.Value); archive.Parameters.AddWithValue(LedgerTestSupport.AtlasEntity.Value);
                var archived = await archive.ExecuteNonQueryAsync(ct);
                Assert.True(archived > 0);
                return await capability.PostInventoryValueCorrectionAsync(context, fact, payload, ct);
            }));

            Assert.Equal("ledger.account_mapping_missing", exception.Code);
            await AssertFactAndEntryAbsentAsync(dataSource, fact);
            await using var connection = await dataSource.OpenConnectionAsync();
            await LedgerTestSupport.SetTenantAsync(connection, tenant);
            var activeMappings = await LedgerTestSupport.ScalarLongAsync(connection, """
                select count(*) from finance_ledger.account_mapping m
                join finance_ledger.account_role r on r.tenant_id=m.tenant_id and r.legal_entity_id=m.legal_entity_id and r.id=m.role_id
                where m.tenant_id=$1 and m.legal_entity_id=$2 and r.code='InventoryAdjustmentGain' and m.status='Active'
                """, ("tenant", tenant.Value), ("entity", LedgerTestSupport.AtlasEntity.Value));
            Assert.True(activeMappings > 0);
        }
    }

    [Fact]
    public async Task CallerRollbackRemovesCorrectionFactJournalAndOutboxTogether()
    {
        var dataSource = NpgsqlDataSource.Create(LedgerTestSupport.RequireConnection());
        await using (dataSource)
        {
            var tenant = LedgerTestSupport.AtlasTenant;
            var capability = new LedgerTransactionCapability(LedgerTestSupport.CreateRepository(dataSource));
            var coordinator = new NpgsqlTransactionCoordinator(dataSource);
            var (fact, payload) = CreateCorrection(PostingDate, -18m);

            await Assert.ThrowsAsync<InjectedRollbackException>(() => coordinator.ExecuteAsync<LedgerPostingResult>(tenant, async (context, ct) =>
            {
                await capability.PostInventoryValueCorrectionAsync(context, fact, payload, ct);
                throw new InjectedRollbackException();
            }));

            await AssertFactAndEntryAbsentAsync(dataSource, fact);
            await using var connection = await dataSource.OpenConnectionAsync();
            await LedgerTestSupport.SetTenantAsync(connection, tenant);
            Assert.Equal(0L, await LedgerTestSupport.ScalarLongAsync(connection, """
                select count(*) from platform.outbox_message
                where tenant_id=$1 and message_type='JournalEntryPostedV1' and payload->>'factId'=$2
                """, ("tenant", tenant.Value), ("factId", fact.FactId.ToString("D"))));
        }
    }

    private static (AccountingFactEnvelope<IAccountingFactPayload> Fact, InventoryValueCorrectionPayload Payload)
        CreateCorrection(DateOnly postingDate, decimal amount)
    {
        var correctionId = Guid.CreateVersion7();
        var identity = $"inventory-value-correction:{correctionId:N}";
        var payload = new InventoryValueCorrectionPayload(correctionId, amount, "EGP", amount, "EGP",
            "GENERAL", $"receipt:{correctionId:N}", $"receipt-line:{correctionId:N}", null, "approved_cost_correction");
        var fact = new AccountingFactEnvelope<IAccountingFactPayload>(Guid.CreateVersion7(), LedgerTestSupport.AtlasTenant,
            LedgerTestSupport.AtlasEntity, AccountingFactTypes.InventoryCostAdjustment, 1, "inventory", identity,
            identity, postingDate, postingDate, payload, Guid.CreateVersion7(), Guid.CreateVersion7());
        return (fact, payload);
    }

    private static async Task<Guid> GetMappedAccountIdAsync(NpgsqlConnection connection, string role)
    {
        await using var command = new NpgsqlCommand("""
            select v.target_account_id
            from finance_ledger.ledger_entity_configuration ec
            join finance_ledger.account_mapping_version v on v.tenant_id=ec.tenant_id and v.legal_entity_id=ec.legal_entity_id
              and v.accounting_configuration_version_id=ec.active_configuration_version_id
            join finance_ledger.account_mapping m on m.tenant_id=v.tenant_id and m.legal_entity_id=v.legal_entity_id and m.id=v.mapping_id
            join finance_ledger.account_role r on r.tenant_id=m.tenant_id and r.legal_entity_id=m.legal_entity_id and r.id=m.role_id
            where ec.tenant_id=$1 and ec.legal_entity_id=$2 and r.code=$3 and ec.active_configuration_version_id is not null
              and r.status='Active' and m.status='Active' and v.status='Active'
              and v.effective_from <= $4 and (v.effective_to is null or v.effective_to >= $4)
            """, connection);
        command.Parameters.AddWithValue(LedgerTestSupport.AtlasTenant.Value);
        command.Parameters.AddWithValue(LedgerTestSupport.AtlasEntity.Value);
        command.Parameters.AddWithValue(role); command.Parameters.AddWithValue(PostingDate);
        var accountId = await command.ExecuteScalarAsync();
        return accountId is Guid id ? id : throw new InvalidOperationException($"No mapped test account exists for {role}.");
    }

    private static async Task AssertFactAndEntryAbsentAsync(NpgsqlDataSource dataSource,
        AccountingFactEnvelope<IAccountingFactPayload> fact)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await LedgerTestSupport.SetTenantAsync(connection, fact.TenantId);
        Assert.Equal(0L, await LedgerTestSupport.ScalarLongAsync(connection,
            "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            ("tenant", fact.TenantId.Value), ("entity", fact.LegalEntityId.Value), ("id", fact.FactId)));
        Assert.Equal(0L, await LedgerTestSupport.ScalarLongAsync(connection,
            "select count(*) from finance_ledger.journal_entry where tenant_id=$1 and legal_entity_id=$2 and fact_id=$3",
            ("tenant", fact.TenantId.Value), ("entity", fact.LegalEntityId.Value), ("id", fact.FactId)));
    }

    private sealed class InjectedRollbackException : Exception;
}
