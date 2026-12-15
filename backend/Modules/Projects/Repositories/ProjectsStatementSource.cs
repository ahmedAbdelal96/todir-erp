using Core.Transactions;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.Projects.Repositories;

public sealed class ProjectsStatementSource(ITransactionCoordinator coordinator, ProjectsRepository projects) : IProjectStatementReader
{
    public async Task<ProjectStatementSnapshot?> ReadAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        CancellationToken cancellationToken = default)
    {
        if (!await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.read", cancellationToken))
            return null;
        includeCosts &= await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.cost.read", cancellationToken);
        includeForecast &= await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.forecast.read", cancellationToken);
        includeBilling &= await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.billing.read", cancellationToken);

        return await coordinator.ExecuteAsync<ProjectStatementSnapshot?>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                with scoped as (
                    select id, legal_entity_id, currency_code from business_projects.project
                    where tenant_id=$1 and legal_entity_id=$2 and id=$3
                ), facts as (
                    select 'ActualCost'::text kind, c.cost_category::text category, trim(c.base_currency)::text currency,
                           sum(c.base_amount) amount, count(*)::int source_count, max(c.created_at) updated_at
                    from business_projects.project_cost_fact c join scoped p on p.id=c.project_id
                    where c.tenant_id=$1 and $4 and c.state='Finalized'
                    group by c.cost_category, c.base_currency
                    union all
                    select 'OpenCommitment', 'Commitment', trim(c.currency_code), sum(c.open_amount), count(*)::int, max(c.updated_at)
                    from business_projects.project_commitment c join scoped p on p.id=c.project_id
                    where c.tenant_id=$1 and $4 and c.state in ('Open','PartiallyActualized')
                    group by c.currency_code
                    union all
                    select 'ForecastEtc', case when f.includes_open_commitments then 'Inclusive' else 'Additional' end,
                           trim(p.currency_code), f.etc_amount, 1, f.created_at
                    from scoped p join lateral (
                        select * from business_projects.project_forecast where tenant_id=$1 and project_id=p.id and state='Approved'
                        order by version_no desc limit 1
                    ) f on true where $5 and p.currency_code is not null
                    union all
                    select 'ForecastEac', 'EAC', trim(p.currency_code), f.eac_amount, 1, f.created_at
                    from scoped p join lateral (
                        select * from business_projects.project_forecast where tenant_id=$1 and project_id=p.id and state='Approved'
                        order by version_no desc limit 1
                    ) f on true where $5 and p.currency_code is not null
                    union all
                    select 'BillingEligible', 'Eligible', trim(c.currency_code), sum(greatest(c.billable_amount-c.invoiced_amount,0)),
                           count(*)::int, max(c.created_at)
                    from business_projects.project_billable_charge c join scoped p on p.id=c.project_id
                    where c.tenant_id=$1 and $6 and c.state in ('Eligible','Requested','PartiallyInvoiced')
                    group by c.currency_code
                )
                select p.id, p.legal_entity_id, now(), f.kind, f.category, f.currency, f.amount, f.source_count, f.updated_at
                from scoped p left join facts f on true order by f.kind, f.category, f.currency
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(projectId);
            command.Parameters.AddWithValue(includeCosts);
            command.Parameters.AddWithValue(includeForecast);
            command.Parameters.AddWithValue(includeBilling);
            var values = new List<ProjectStatementValue>();
            DateTimeOffset? readAt = null;
            await using (var reader = await command.ExecuteReaderAsync(token))
            {
                while (await reader.ReadAsync(token))
                {
                    readAt ??= reader.GetFieldValue<DateTimeOffset>(2);
                    if (!reader.IsDBNull(3))
                        values.Add(new(reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetDecimal(6),
                            reader.GetInt32(7), reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8)));
                }
            }
            if (readAt is null) return null;
            var invoiceLinks = new List<ProjectInvoiceStatementLink>();
            var hasCorrections = false;
            if (includeBilling)
            {
                await using (var corrections = new NpgsqlCommand("""
                    select exists(select 1 from business_projects.project_invoice_correction
                      where tenant_id=$1 and project_id=$2 and state='Applied')
                    """, context.Connection, context.Transaction))
                {
                    corrections.Parameters.AddWithValue(tenantId.Value);
                    corrections.Parameters.AddWithValue(projectId);
                    hasCorrections = (bool)(await corrections.ExecuteScalarAsync(token) ?? false);
                }
                await using var links = new NpgsqlCommand("""
                    select a.invoice_id,trim(r.currency_code),sum(a.allocated_amount) from business_projects.project_invoice_allocation a
                    join business_projects.project_invoice_request r on r.tenant_id=a.tenant_id and r.id=a.invoice_request_id
                    join business_projects.project p on p.tenant_id=r.tenant_id and p.id=r.project_id
                    where a.tenant_id=$1 and p.legal_entity_id=$2 and r.project_id=$3 and a.invoice_id is not null and a.allocated_amount>0
                    group by a.invoice_id,r.currency_code order by a.invoice_id limit 501
                    """, context.Connection, context.Transaction);
                links.Parameters.AddWithValue(tenantId.Value);
                links.Parameters.AddWithValue(legalEntityId);
                links.Parameters.AddWithValue(projectId);
                await using var linkReader = await links.ExecuteReaderAsync(token);
                while (await linkReader.ReadAsync(token)) invoiceLinks.Add(new(linkReader.GetGuid(0), linkReader.GetString(1), linkReader.GetDecimal(2)));
            }
            return new(projectId, legalEntityId, readAt.Value, values, values.Any(value => value.Kind == "ForecastEac"),
                invoiceLinks.Take(500).ToArray(), invoiceLinks.Count <= 500, hasCorrections);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<ProjectSelectionReference>> SearchAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int limit, CancellationToken cancellationToken = default) =>
        coordinator.ExecuteAsync<IReadOnlyList<ProjectSelectionReference>>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                select p.id,p.project_number,p.name,p.lifecycle_state from business_projects.project p
                where p.tenant_id=$1 and p.legal_entity_id=$2 and p.lifecycle_state in ('Active','ExecutionCompleted')
                  and ($5::text is null or position(lower($5) in lower(p.name))>0 or position(lower($5) in lower(p.project_number))>0)
                  and (exists(select 1 from business_projects.project_team_member t where t.tenant_id=p.tenant_id and t.project_id=p.id
                         and t.user_id=$3 and t.active_from<=current_date and (t.active_to is null or t.active_to>=current_date))
                       or exists(select 1 from platform.membership_role_assignment a join platform.role_permission r
                         on r.tenant_id=a.tenant_id and r.role_id=a.role_id where a.tenant_id=p.tenant_id and a.membership_id=$4
                         and r.permission_code='projects.read' and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=p.legal_entity_id))))
                order by p.project_number,p.id limit $6
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(actorId);
            command.Parameters.AddWithValue(membershipId);
            command.Parameters.AddWithValue(string.IsNullOrWhiteSpace(search) ? (object)DBNull.Value : search.Trim()[..Math.Min(search.Trim().Length, 100)]);
            command.Parameters.AddWithValue(Math.Clamp(limit, 1, 100));
            var items = new List<ProjectSelectionReference>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            return items;
        }, cancellationToken);

    public async Task<ProjectSelectionReference?> FindAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, CancellationToken cancellationToken = default)
    {
        if (!await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.read", cancellationToken)) return null;
        return await coordinator.ExecuteAsync<ProjectSelectionReference?>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("select id,project_number,name,lifecycle_state from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and id=$3", context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(projectId);
            await using var reader = await command.ExecuteReaderAsync(token);
            return await reader.ReadAsync(token) ? new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)) : null;
        }, cancellationToken);
    }
}
