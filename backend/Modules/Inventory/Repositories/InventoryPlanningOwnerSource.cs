using Npgsql;
using Shared.Contracts.Planning;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory.Repositories;

/// <summary>Exposes immutable inventory valuation movements as operational planning facts.</summary>
public sealed class InventoryPlanningOwnerSource(NpgsqlDataSource dataSource) : IPlanningOwnerReconciliationSource
{
    public string SourceModule => "inventory";
    public async Task<IReadOnlyList<PlanningOwnerFinancialFact>> ListFinancialFactsAsync(TenantId tenantId, Guid? legalEntityId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection)) { tenant.Parameters.AddWithValue(tenantId.Value.ToString("D")); await tenant.ExecuteNonQueryAsync(cancellationToken); }
        const string sql = """
            select id,legal_entity_id,effective_date,currency_code,value_delta,recorded_at,fact_kind
            from (
                select v.id,v.legal_entity_id,v.effective_at::date as effective_date,v.currency_code,
                       v.value_delta,v.created_at as recorded_at,'valuation'::text as fact_kind,v.effective_at as sort_at
                from business_inventory.valuation_entry v
                where v.tenant_id=$1 and ($2::uuid is null or v.legal_entity_id=$2)
                union all
                select c.id,c.legal_entity_id,c.effective_at::date,c.currency_code,c.posted_signed_value_delta,
                       e.occurred_at,'value-correction'::text,c.effective_at
                from business_inventory.inventory_value_correction c
                join business_inventory.inventory_value_correction_event e on e.tenant_id=c.tenant_id
                  and e.legal_entity_id=c.legal_entity_id and e.correction_id=c.id and e.event_type='Posted'
                where c.tenant_id=$1 and ($2::uuid is null or c.legal_entity_id=$2)
            ) facts
            order by sort_at,id
            """;
        await using var command = new NpgsqlCommand(sql, connection); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(legalEntityId.HasValue ? legalEntityId.Value : DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); var facts = new List<PlanningOwnerFinancialFact>();
        while (await reader.ReadAsync(cancellationToken)) { var date = reader.GetFieldValue<DateOnly>(2); var kind = reader.GetString(6); facts.Add(new(SourceModule, reader.GetGuid(0).ToString("D"), kind, reader.GetFieldValue<DateTimeOffset>(5).UtcDateTime.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), reader.GetGuid(1), new(date.Year, date.Month, 1), "INVENTORY_VALUE", "{}", kind == "value-correction" ? "InventoryValueCorrection" : "InventoryValuation", reader.GetDecimal(4), reader.GetString(3).Trim(), reader.GetGuid(0).ToString("D"), "Operational")); }
        return facts;
    }
}
