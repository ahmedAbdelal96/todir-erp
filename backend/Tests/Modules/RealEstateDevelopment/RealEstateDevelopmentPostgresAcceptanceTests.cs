using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Services;
using Npgsql;
using Xunit;

namespace Tests.Modules.RealEstateDevelopment;

public sealed class RealEstateDevelopmentPostgresAcceptanceTests
{
    [Fact]
    public async Task CollectionSeedIsUnlinkedAndScopedWithoutInventingReceivables()
    {
        await using var database = OpenDatabase();
        var tenant = Stable("tenant:atlas");
        var entity = Stable($"{tenant:D}:legal-entity");
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetScopeAsync(connection,transaction,tenant,entity);
        await using var command = new NpgsqlCommand("""
            select c.legal_effect_state,c.finance_effect_state,v.total_consideration,v.schedule_snapshot->2->>'DueDateBasis',
                (select count(*) from business_real_estate.issued_obligation o where o.tenant_id=c.tenant_id and o.contract_id=c.id)
            from business_real_estate.sale_contract c join business_real_estate.sale_contract_revision v
                on v.tenant_id=c.tenant_id and v.contract_id=c.id and v.revision=1
            where c.contract_number='NILE-2026-302'
            """,connection,transaction);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("PendingReview",reader.GetString(0));
            Assert.Equal("NotRequested",reader.GetString(1));
            Assert.Equal(1200000m,reader.GetDecimal(2));
            Assert.Equal("EventTriggered",reader.GetString(3));
            Assert.Equal(0L,reader.GetInt64(4));
        }
        await SetScopeAsync(connection,transaction,tenant,Guid.NewGuid());
        Assert.Null(await command.ExecuteScalarAsync());
        await SetScopeAsync(connection,transaction,Guid.NewGuid(),entity);
        Assert.Null(await command.ExecuteScalarAsync());
        await using var guard = new NpgsqlCommand("""
            select count(*) from pg_class where oid in ('business_real_estate.issued_obligation'::regclass,
                'business_real_estate.contract_amendment'::regclass,'business_real_estate.schedule_event'::regclass,
                'finance_payments.instrument_event'::regclass) and relrowsecurity and relforcerowsecurity
                and not has_table_privilege(current_user,oid,'UPDATE, DELETE, TRUNCATE')
            """,connection,transaction);
        Assert.Equal(4L,await guard.ExecuteScalarAsync());
    }

    [Theory]
    [InlineData(2028, 31, 1, "SameDayOrLast", 2, 29)]
    [InlineData(2027, 30, 1, "SameDayOrLast", 2, 28)]
    [InlineData(2027, 30, 2, "SameDayOrLast", 3, 30)]
    [InlineData(2027, 15, 2, "MonthEnd", 3, 31)]
    public void CalendarRowsUseTheOriginalLocalSignature(int year, int day, int offset, string rule, int month, int expectedDay)
    {
        var row = new ContractScheduleInput(2, 80_000m, "EGP", "RecurringCalendar", null, "INSTALLMENT",
            Calendar: new(offset, rule));
        var normalized = RealEstateCommercialRules.NormalizeContractSchedule(row);
        Assert.Equal(new DateOnly(year, month, expectedDay),
            RealEstateCommercialRules.ResolveSignedMaturity(normalized, new DateOnly(year, 1, day)).DueDate);
        Assert.Throws<RealEstateDevelopmentException>(() => RealEstateCommercialRules.NormalizeContractSchedule(row with { Calendar = null }));
        Assert.Throws<RealEstateDevelopmentException>(() => RealEstateCommercialRules.NormalizeContractSchedule(row with { DaysAfterBasis = 1 }));
    }

    [Fact]
    public void SignedMaturityPreservesSnapshotFixedDatesAndConditionalRows()
    {
        var signed = new DateOnly(2026, 12, 29);
        var down = new ContractScheduleInput(1, 240_000m, "EGP", "ContractDate", null, "DOWNPAYMENT");
        var fixedRow = down with { DueDateBasis = "FixedDate", DueDate = new DateOnly(2027, 1, 31) };
        var conditional = down with { DueDateBasis = "EventTriggered" };
        Assert.Equal(down with { DueDate = signed }, RealEstateCommercialRules.ResolveSignedMaturity(down, signed));
        Assert.Null(down.DueDate);
        Assert.Equal(new DateOnly(2027, 1, 3), RealEstateCommercialRules.ResolveSignedMaturity(down with { DaysAfterBasis = 5 }, signed).DueDate);
        Assert.Throws<RealEstateDevelopmentException>(() => RealEstateCommercialRules.NormalizeContractSchedule(fixedRow with { DaysAfterBasis = 1 }));
        Assert.Throws<RealEstateDevelopmentException>(() => RealEstateCommercialRules.NormalizeContractSchedule(down with { DaysAfterBasis = -1 }));
        Assert.Equal(fixedRow, RealEstateCommercialRules.ResolveSignedMaturity(fixedRow, signed));
        Assert.Equal(conditional, RealEstateCommercialRules.ResolveSignedMaturity(conditional, signed));
    }

    [Fact]
    public void PaymentPlanRequiresAResidualUnlessPercentageRowsReconcileExactly()
    {
        var percentagePlan = new[]
        {
            new PaymentPlanLineInput(1, "Percentage", null, 30m, "ContractDate", null, 0),
            new PaymentPlanLineInput(2, "Percentage", null, 70m, "Handover", null, null)
        };
        var percentagePlanWithGap = new[]
        {
            new PaymentPlanLineInput(1, "Percentage", null, 30m, "ContractDate", null, 0),
            new PaymentPlanLineInput(2, "Percentage", null, 60m, "Handover", null, null)
        };
        var fixedWithoutResidual = new[]
        {
            new PaymentPlanLineInput(1, "FixedAmount", 100m, null, "ContractDate", null, 0)
        };
        var fixedWithResidual = fixedWithoutResidual.Append(
            new PaymentPlanLineInput(2, "Residual", null, null, "Handover", null, null)).ToArray();

        Assert.True(RealEstateCommercialRules.IsPaymentPlanComplete(percentagePlan));
        Assert.False(RealEstateCommercialRules.IsPaymentPlanComplete(percentagePlanWithGap));
        Assert.False(RealEstateCommercialRules.IsPaymentPlanComplete(fixedWithoutResidual));
        Assert.True(RealEstateCommercialRules.IsPaymentPlanComplete(fixedWithResidual));
    }

    [Fact]
    public async Task OfferReplayReturnsThePersistedSnapshotWithoutRecalculatingCurrentPrices()
    {
        await using var database = OpenDatabase();
        var tenant = Stable("tenant:atlas");
        var entity = Stable($"{tenant:D}:legal-entity");
        var developmentId = Guid.Empty;
        var rightId = Guid.Empty;
        var unitId = Guid.Empty;
        var offerId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var actorId = Guid.Empty;
        var createdAt = new DateTimeOffset(2026, 12, 15, 10, 30, 0, TimeSpan.Zero);
        await using (var connection = await database.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetScopeAsync(connection, transaction, tenant, entity);
            await using (var seed = new NpgsqlCommand("select d.id,d.created_by,p.id,r.id from business_real_estate.development d join business_real_estate.property_unit p on p.tenant_id=d.tenant_id and p.development_id=d.id join business_real_estate.property_right r on r.tenant_id=p.tenant_id and r.unit_id=p.id where d.tenant_id=$1 and d.legal_entity_id=$2 and d.development_code='DEV-ATLAS-01' and r.right_code='UNIT-SEED-001'", connection, transaction))
            {
                seed.Parameters.AddWithValue(tenant);
                seed.Parameters.AddWithValue(entity);
                await using var reader = await seed.ExecuteReaderAsync();
                if (!await reader.ReadAsync()) throw new InvalidOperationException("The deterministic Real Estate Seed is missing.");
                developmentId = reader.GetGuid(0);
                actorId = reader.GetGuid(1);
                unitId = reader.GetGuid(2);
                rightId = reader.GetGuid(3);
            }
            await transaction.CommitAsync();
        }

        var terms = new OfferPreviewResult(rightId,
            unitId, "APT-001", Guid.NewGuid(), Guid.NewGuid(), 100_000m, 0m, 100_000m, "EGP",
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 31),
            [new(1, "UNITPRICE", "Percentage", 100_000m, "EGP", new DateOnly(2026, 12, 31), "FixedDate")],
            "persisted-fingerprint", 1, 1, 1);
        var request = new CreateOfferRequest(
            new(rightId, terms.PriceListVersionId, terms.PaymentPlanVersionId, null, terms.PriceDate, terms.ValidUntil),
            "persisted-fingerprint");
        var key = "w4-offer-replay-snapshot";
        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request)))).ToLowerInvariant();

        await using (var connection = await database.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetScopeAsync(connection, transaction, tenant, entity);
            await using (var offer = new NpgsqlCommand("insert into business_real_estate.offer(tenant_id,id,legal_entity_id,development_id,property_right_id,state,current_revision,valid_until,created_by,created_at) values($1,$2,$3,$4,$5,'Draft',1,$6,$7,$8)", connection, transaction))
            {
                offer.Parameters.AddWithValue(tenant);
                offer.Parameters.AddWithValue(offerId);
                offer.Parameters.AddWithValue(entity);
                offer.Parameters.AddWithValue(developmentId);
                offer.Parameters.AddWithValue(rightId);
                offer.Parameters.AddWithValue(terms.ValidUntil);
                offer.Parameters.AddWithValue(actorId);
                offer.Parameters.AddWithValue(createdAt);
                await offer.ExecuteNonQueryAsync();
            }
            var commercialSnapshot = JsonSerializer.Serialize(new
            {
                terms.PropertyRightId, terms.PropertyUnitId, terms.UnitCode, terms.PriceListVersionId,
                terms.PaymentPlanVersionId, terms.BasePrice, terms.DiscountAmount, terms.NegotiatedPrice,
                terms.CurrencyCode, terms.PriceDate, terms.ValidUntil, terms.SnapshotFingerprint,
                terms.PropertyVersion, terms.PriceListRevision, terms.PaymentPlanRevision
            });
            var scheduleSnapshot = JsonSerializer.Serialize(terms.Schedule);
            await using (var revision = new NpgsqlCommand("insert into business_real_estate.offer_revision(tenant_id,id,legal_entity_id,offer_id,revision,currency_code,base_price,negotiated_price,discount_amount,commercial_snapshot,schedule_snapshot,valid_from,valid_until,created_by) values($1,$2,$3,$4,1,'EGP',100000,100000,0,$5::jsonb,$6::jsonb,$7,$8,$9)", connection, transaction))
            {
                revision.Parameters.AddWithValue(tenant);
                revision.Parameters.AddWithValue(revisionId);
                revision.Parameters.AddWithValue(entity);
                revision.Parameters.AddWithValue(offerId);
                revision.Parameters.AddWithValue(commercialSnapshot);
                revision.Parameters.AddWithValue(scheduleSnapshot);
                revision.Parameters.AddWithValue(terms.PriceDate);
                revision.Parameters.AddWithValue(terms.ValidUntil);
                revision.Parameters.AddWithValue(actorId);
                await revision.ExecuteNonQueryAsync();
            }
            await using (var operation = new NpgsqlCommand("insert into business_real_estate.command_operation(tenant_id,id,legal_entity_id,operation_type,idempotency_key,payload_hash,result_reference,result_state,actor_id,correlation_id) values($1,$2,$3,'offer.create',$4,$5,$6,'Draft',$7,$8)", connection, transaction))
            {
                operation.Parameters.AddWithValue(tenant);
                operation.Parameters.AddWithValue(Guid.NewGuid());
                operation.Parameters.AddWithValue(entity);
                operation.Parameters.AddWithValue(key);
                operation.Parameters.AddWithValue(payloadHash);
                operation.Parameters.AddWithValue(offerId);
                operation.Parameters.AddWithValue(actorId);
                operation.Parameters.AddWithValue(Guid.NewGuid());
                await operation.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
        }

        var repo = new global::Modules.RealEstateDevelopment.Repositories.RealEstateDevelopmentRepository(database, null!);
        var service = new RealEstateDevelopmentService(repo,
            new NullModuleLifecycleEnforcer(), null!, null!, null!, null!);
        var replay = await service.CreateOfferAsync(new global::Shared.Primitives.Identifiers.TenantId(tenant), entity, actorId, Guid.NewGuid(), Guid.NewGuid(), key, request, CancellationToken.None);

        Assert.Equal(offerId, replay.Id);
        Assert.Equal(createdAt, replay.CreatedAt);
        Assert.Equal(terms.PropertyRightId, replay.Terms.PropertyRightId);
        Assert.Equal(terms.PropertyUnitId, replay.Terms.PropertyUnitId);
        Assert.Equal(terms.SnapshotFingerprint, replay.Terms.SnapshotFingerprint);
        Assert.Equal(100_000m, replay.Terms.Schedule.Single().Amount);
    }

    [Fact]
    public async Task DevelopmentSeedPreservesUnverifiedSellerAndUnreleasedProperty()
    {
        await using var database = OpenDatabase();
        var tenant = Stable("tenant:atlas");
        var entity = Stable($"{tenant:D}:legal-entity");
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetScopeAsync(connection, transaction, tenant, entity);
        await using var command = new NpgsqlCommand("""
            select d.authority_state,p.release_state,a.verified,
                   (select count(*) from business_real_estate.property_location l where l.tenant_id=d.tenant_id and l.development_id=d.id)
            from business_real_estate.development d
            join business_real_estate.property_unit p on p.tenant_id=d.tenant_id and p.development_id=d.id
            join business_real_estate.right_conflict_atom a on a.tenant_id=p.tenant_id and a.unit_id=p.id
            where d.tenant_id=$1 and d.legal_entity_id=$2 and d.development_code='DEV-ATLAS-01'
            """, connection, transaction);
        command.Parameters.AddWithValue(tenant); command.Parameters.AddWithValue(entity);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("Unverified", reader.GetString(0));
            Assert.Equal("Unreleased", reader.GetString(1));
            Assert.False(reader.GetBoolean(2));
            Assert.Equal(4, reader.GetInt32(3));
            Assert.False(await reader.ReadAsync());
        }
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task NewSectorTablesEnforceTenantAndLegalEntityRls()
    {
        await using var database = OpenDatabase();
        var tenant = Stable("tenant:atlas");
        var entity = Stable($"{tenant:D}:legal-entity");
        var wrongEntity = Stable($"{tenant:D}:legal-entity:secondary");
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetScopeAsync(connection, transaction, tenant, wrongEntity);
        await using var command = new NpgsqlCommand("select count(*) from business_real_estate.development where tenant_id=$1", connection, transaction);
        command.Parameters.AddWithValue(tenant);
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        await SetScopeAsync(connection, transaction, Guid.NewGuid(), entity);
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task ExclusiveOccupancyHasDatabaseUniqueConstraint()
    {
        await using var database = OpenDatabase();
        await using var connection = await database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            select i.indisunique and i.indisprimary
            from pg_index i
            join pg_class t on t.oid=i.indrelid
            join pg_namespace n on n.oid=t.relnamespace
            where n.nspname='business_real_estate' and t.relname='active_right_slot'
            """, connection);
        Assert.True((bool)(await command.ExecuteScalarAsync() ?? false));
    }

    [Fact]
    public async Task CompetingDatabaseSessionsCannotOccupyTheSamePropertyRightAtom()
    {
        await using var database = OpenDatabase();
        var tenant = Stable("tenant:atlas");
        var entity = Stable($"{tenant:D}:legal-entity");
        Guid developmentId;
        Guid atomId;
        Guid actorId;

        await using (var connection = await database.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetScopeAsync(connection, transaction, tenant, entity);
            await using var seed = new NpgsqlCommand("select d.id,a.id,d.created_by from business_real_estate.development d join business_real_estate.property_unit p on p.tenant_id=d.tenant_id and p.development_id=d.id join business_real_estate.right_conflict_atom a on a.tenant_id=p.tenant_id and a.unit_id=p.id where d.tenant_id=$1 and d.legal_entity_id=$2 and d.development_code='DEV-ATLAS-01' order by p.unit_code limit 1", connection, transaction);
            seed.Parameters.AddWithValue(tenant);
            seed.Parameters.AddWithValue(entity);
            await using var reader = await seed.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            developmentId = reader.GetGuid(0);
            atomId = reader.GetGuid(1);
            actorId = reader.GetGuid(2);
            await reader.DisposeAsync();
            await transaction.CommitAsync();
        }

        using var start = new Barrier(2);
        var outcomes = await Task.WhenAll(
            TryOccupyAsync(database, tenant, entity, developmentId, atomId, actorId, start),
            TryOccupyAsync(database, tenant, entity, developmentId, atomId, actorId, start));

        Assert.Equal(1, outcomes.Count(outcome => outcome));
        await using var verifyConnection = await database.OpenConnectionAsync();
        await using var verifyTransaction = await verifyConnection.BeginTransactionAsync();
        await SetScopeAsync(verifyConnection, verifyTransaction, tenant, entity);
        await using var count = new NpgsqlCommand("select count(*) from business_real_estate.active_right_slot where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and atom_id=$4", verifyConnection, verifyTransaction);
        count.Parameters.AddWithValue(tenant);
        count.Parameters.AddWithValue(entity);
        count.Parameters.AddWithValue(developmentId);
        count.Parameters.AddWithValue(atomId);
        Assert.Equal(1L, Convert.ToInt64(await count.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        await verifyTransaction.RollbackAsync();
    }

    private static async Task<bool> TryOccupyAsync(NpgsqlDataSource database, Guid tenant, Guid entity,
        Guid developmentId, Guid atomId, Guid actorId, Barrier start)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetScopeAsync(connection, transaction, tenant, entity);
        var claimId = Guid.NewGuid();
        await using (var claim = new NpgsqlCommand("insert into business_real_estate.property_claim(tenant_id,id,legal_entity_id,development_id,claim_kind,claim_state,created_by) values($1,$2,$3,$4,'Reservation','Active',$5)", connection, transaction))
        {
            claim.Parameters.AddWithValue(tenant);
            claim.Parameters.AddWithValue(claimId);
            claim.Parameters.AddWithValue(entity);
            claim.Parameters.AddWithValue(developmentId);
            claim.Parameters.AddWithValue(actorId);
            await claim.ExecuteNonQueryAsync();
        }

        Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(10)));
        try
        {
            await using var slot = new NpgsqlCommand("insert into business_real_estate.active_right_slot(tenant_id,legal_entity_id,development_id,atom_id,claim_id) values($1,$2,$3,$4,$5)", connection, transaction);
            slot.Parameters.AddWithValue(tenant);
            slot.Parameters.AddWithValue(entity);
            slot.Parameters.AddWithValue(developmentId);
            slot.Parameters.AddWithValue(atomId);
            slot.Parameters.AddWithValue(claimId);
            await slot.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
            return true;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync();
            return false;
        }
    }

    private static NpgsqlDataSource OpenDatabase()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION through the disposable acceptance runner.");
        return NpgsqlDataSource.Create(connectionString);
    }

    private static async Task SetScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenant, Guid entity)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.ToString("D")); command.Parameters.AddWithValue(entity.ToString("D"));
        await command.ExecuteNonQueryAsync();
    }

    private static Guid Stable(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"development-seed:2026-10-10:{value}"));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes[..16]);
    }
}
