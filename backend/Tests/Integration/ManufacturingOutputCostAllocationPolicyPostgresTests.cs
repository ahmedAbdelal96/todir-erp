using Npgsql;
using Xunit;

namespace IntegrationTests;

public sealed class ManufacturingOutputCostAllocationPolicyPostgresTests
{
    [ManufacturingPolicyPostgresFact]
    public async Task ApprovedPolicyVersionIsTenantScopedImmutableAndBoundToOutputIntent()
    {
        var connectionString = Connection();
        var tenantId = TenantId();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, "select set_config('app.tenant_id',$1,false)", tenantId.ToString("D"));

        Guid orderId;
        Guid legalEntityId;
        Guid plantId;
        Guid productVariantId;
        decimal orderedBaseQuantity;
        string uomCode;
        string currencyCode;
        await using (var order = new NpgsqlCommand("""
            select o.id,o.legal_entity_id,o.plant_id,o.product_variant_id,coalesce(o.ordered_base_quantity,o.ordered_qty),o.uom_code,le.base_currency_code
              from business_manufacturing.production_order o
              join platform.legal_entity le on le.tenant_id=o.tenant_id and le.id=o.legal_entity_id
             where o.tenant_id=$1 and coalesce(o.ordered_base_quantity,o.ordered_qty) > 0
               and le.base_currency_code is not null
             order by o.id limit 1
            """, connection, transaction))
        {
            order.Parameters.AddWithValue(tenantId);
            await using var reader = await order.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "Development Seed must provide a production order suitable for the isolated policy fixture.");
            orderId = reader.GetGuid(0);
            legalEntityId = reader.GetGuid(1);
            plantId = reader.GetGuid(2);
            productVariantId = reader.GetGuid(3);
            orderedBaseQuantity = reader.GetDecimal(4);
            uomCode = reader.GetString(5);
            currencyCode = reader.GetString(6).Trim();
        }

        var policyId = Guid.CreateVersion7();
        var lineId = Guid.CreateVersion7();
        var outputId = Guid.CreateVersion7();
        var allocationId = Guid.CreateVersion7();
        var creatorId = Guid.CreateVersion7();
        var approverId = Guid.CreateVersion7();
        var idempotencyKey = $"manufacturing-policy-pg:{Guid.CreateVersion7():N}";
        var version = await ScalarAsync<int>(connection, transaction,
            "select coalesce(max(version),0)+1 from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3",
            tenantId, legalEntityId, plantId);
        var effectiveDate = DateOnly.FromDateTime(DateTime.UtcNow);

        await ExecuteAsync(connection, transaction, """
            insert into business_manufacturing.output_cost_allocation_policy
                (tenant_id,id,legal_entity_id,plant_id,version,effective_from,currency_code,state,residual_treatment,loss_treatment,created_by)
            values($1,$2,$3,$4,$5,$6,$7,'Draft','RetainInWip','RetainInWip',$8)
            """, tenantId, policyId, legalEntityId, plantId, version, effectiveDate, currencyCode, creatorId);
        await ExecuteAsync(connection, transaction, """
            insert into business_manufacturing.output_cost_allocation_policy_line
                (tenant_id,id,policy_id,sequence_no,output_type,product_variant_id,planned_base_quantity,allocation_basis,allocation_value)
            values($1,$2,$3,1,'Good',$4,$5,'FixedValue',500)
            """, tenantId, lineId, policyId, productVariantId, orderedBaseQuantity);
        await AssertTriggerRejectsAsync(connection, transaction,
            "update business_manufacturing.output_cost_allocation_policy set state='Approved',approved_by=$1,approved_at=now() where tenant_id=$2 and id=$3",
            creatorId, tenantId, policyId);
        await ExecuteAsync(connection, transaction,
            "update business_manufacturing.output_cost_allocation_policy set state='Approved',approved_by=$1,approved_at=now() where tenant_id=$2 and id=$3",
            approverId, tenantId, policyId);

        var selectedVersion = await ScalarAsync<int>(connection, transaction, """
            select version from business_manufacturing.output_cost_allocation_policy
             where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3 and state='Approved' and effective_from <= $4
             order by effective_from desc,version desc limit 1
            """, tenantId, legalEntityId, plantId, effectiveDate);
        Assert.Equal(version, selectedVersion);

        await AssertTriggerRejectsAsync(connection, transaction, "update business_manufacturing.output_cost_allocation_policy set effective_from=effective_from+1 where tenant_id=$1 and id=$2", tenantId, policyId);
        await AssertTriggerRejectsAsync(connection, transaction, "delete from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and id=$2", tenantId, policyId);
        await AssertTriggerRejectsAsync(connection, transaction, "update business_manufacturing.output_cost_allocation_policy_line set allocation_value=501 where tenant_id=$1 and id=$2", tenantId, lineId);
        await AssertTriggerRejectsAsync(connection, transaction, "delete from business_manufacturing.output_cost_allocation_policy_line where tenant_id=$1 and id=$2", tenantId, lineId);

        var requestPayload = System.Text.Json.JsonSerializer.Serialize(new
        {
            Quantity = 1m,
            UomCode = uomCode,
            OutputType = "Good",
            IdempotencyKey = idempotencyKey,
            EffectiveDate = effectiveDate,
            ProductVariantId = productVariantId
        });
        await ExecuteAsync(connection, transaction, """
            insert into business_manufacturing.production_output
                (tenant_id,id,production_order_id,product_variant_id,output_type,quantity,uom_code,inventory_receipt_status,
                 provisional_value,unit_cost_snapshot,currency_code,idempotency_key,actor_id,request_hash,request_payload,
                 conversion_factor_snapshot,base_quantity,order_uom_quantity,conversion_snapshot_verified,
                 allocation_policy_id,allocation_policy_version,allocation_policy_line_id,effective_date)
            values($1,$2,$3,$4,'Good',1,$5,'Pending',5,5,$6,$7,$8,'fixture-hash',$9::jsonb,1,1,1,true,$10,$11,$12,$13)
            """, tenantId, outputId, orderId, productVariantId, uomCode, currencyCode, idempotencyKey, creatorId,
            requestPayload, policyId, version, lineId, effectiveDate);
        await ExecuteAsync(connection, transaction, """
            insert into business_manufacturing.production_cost_allocation
                (tenant_id,id,production_order_id,output_id,allocation_basis,allocation_value,allocated_amount,currency_code,
                 idempotency_key,policy_id,policy_version,policy_line_id)
            values($1,$2,$3,$4,'FixedValue',500,5,$5,$6,$7,$8,$9)
            """, tenantId, allocationId, orderId, outputId, currencyCode, $"output-allocation:{idempotencyKey}", policyId, version, lineId);
        var boundSnapshot = await ScalarAsync<bool>(connection, transaction, """
            select exists(
                select 1 from business_manufacturing.production_output o
                join business_manufacturing.production_cost_allocation a on a.tenant_id=o.tenant_id and a.output_id=o.id
                where o.tenant_id=$1 and o.id=$2 and o.allocation_policy_id=$3 and o.allocation_policy_version=$4
                  and o.allocation_policy_line_id=$5 and o.effective_date=$6
                  and a.policy_id=o.allocation_policy_id and a.policy_version=o.allocation_policy_version
                  and a.policy_line_id=o.allocation_policy_line_id and a.allocated_amount=o.provisional_value)
            """, tenantId, outputId, policyId, version, lineId, effectiveDate);
        Assert.True(boundSnapshot, "The approved version and amount must be persisted with the pending Inventory receipt intent.");

        var otherTenantId = Guid.CreateVersion7();
        await ExecuteAsync(connection, transaction, "select set_config('app.tenant_id',$1,false)", otherTenantId.ToString("D"));
        var hidden = await ScalarAsync<long>(connection, transaction,
            "select count(*) from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and id=$2", tenantId, policyId);
        Assert.Equal(0L, hidden);

        await transaction.RollbackAsync();
    }

    private static async Task AssertTriggerRejectsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await ExecuteAsync(connection, transaction, "savepoint policy_immutability_check");
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, transaction, sql, values));
        Assert.Equal("P0001", error.SqlState);
        await ExecuteAsync(connection, transaction, "rollback to savepoint policy_immutability_check");
        await ExecuteAsync(connection, transaction, "release savepoint policy_immutability_check");
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null
            ? throw new InvalidOperationException("The SQL scalar fixture returned NULL.")
            : (T)Convert.ChangeType(result, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Connection()
    {
        var value = Environment.GetEnvironmentVariable("TODIR_MFG_P0_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(value), "TODIR_MFG_P0_TEST_CONNECTION must target an isolated PostgreSQL database.");
        var builder = new NpgsqlConnectionStringBuilder(value);
        Assert.NotEqual("todir", builder.Database, StringComparer.OrdinalIgnoreCase);
        Assert.True(builder.Database?.StartsWith("acceptance_", StringComparison.OrdinalIgnoreCase) == true
            || builder.Database?.Contains("test", StringComparison.OrdinalIgnoreCase) == true
            || builder.Database?.Contains("p0", StringComparison.OrdinalIgnoreCase) == true,
            "The acceptance connection must target an explicitly isolated database.");
        return builder.ConnectionString;
    }

    private static Guid TenantId()
    {
        var value = Environment.GetEnvironmentVariable("TODIR_MFG_P0_TENANT_ID");
        Assert.True(Guid.TryParse(value, out var tenantId), "TODIR_MFG_P0_TENANT_ID must identify the seeded acceptance tenant.");
        return tenantId;
    }

    private sealed class ManufacturingPolicyPostgresFactAttribute : FactAttribute
    {
        public ManufacturingPolicyPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_MFG_P0_TEST_CONNECTION"))
                || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_MFG_P0_TENANT_ID")))
                Skip = "TODIR_MFG_P0_TEST_CONNECTION and TODIR_MFG_P0_TENANT_ID are required.";
        }
    }
}
