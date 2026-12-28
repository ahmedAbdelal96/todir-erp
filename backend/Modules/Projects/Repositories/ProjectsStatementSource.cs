using Core.Transactions;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.Projects.Repositories;

public sealed class ProjectsStatementSource(ITransactionCoordinator coordinator, ProjectsRepository projects) : IProjectStatementReader
{
    public Task<ProjectStatementSnapshot?> ReadAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        CancellationToken cancellationToken = default) => ReadScopedAsync(tenantId, legalEntityId, projectId, actorId,
            membershipId, includeCosts, includeForecast, includeBilling, new(), cancellationToken);

    public async Task<ProjectStatementSnapshot?> ReadScopedAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        ProjectStatementScope scope, CancellationToken cancellationToken = default)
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
                      and ($7::date is null or c.fact_date >= $7) and ($8::date is null or c.fact_date <= $8)
                      and ($9::text is null or trim(c.base_currency)=$9)
                      and ($10::text[] is null or c.state=any($10)) and ($11::text[] is null or c.source_id=any($11))
                      and ($13::text[] is null or (c.source_module || ':' || c.source_id)=any($13))
                      and ($12::text[] is null or c.source_module=any($12))
                    group by c.cost_category, c.base_currency
                    union all
                    select 'OpenCommitment', 'Commitment', trim(c.currency_code), sum(c.open_amount), count(*)::int, max(c.updated_at)
                    from business_projects.project_commitment c join scoped p on p.id=c.project_id
                    where c.tenant_id=$1 and $4 and c.state in ('Open','PartiallyActualized')
                      and ($7::date is null or c.commitment_date >= $7) and ($8::date is null or c.commitment_date <= $8)
                      and ($9::text is null or trim(c.currency_code)=$9)
                      and ($10::text[] is null or c.state=any($10)) and ($11::text[] is null or c.source_id=any($11))
                      and ($12::text[] is null or c.source_module=any($12))
                      and ($13::text[] is null or (c.source_module || ':' || c.source_id)=any($13))
                    group by c.currency_code
                    union all
                    select 'ForecastEtc', case when f.includes_open_commitments then 'Inclusive' else 'Additional' end,
                           trim(p.currency_code), f.etc_amount, 1, f.created_at
                    from scoped p join lateral (
                        select * from business_projects.project_forecast where tenant_id=$1 and project_id=p.id and state='Approved'
                        order by version_no desc limit 1
                    ) f on true where $5 and p.currency_code is not null
                      and ($7::date is null or f.created_at::date >= $7) and ($8::date is null or f.created_at::date <= $8)
                      and ($9::text is null or trim(p.currency_code)=$9)
                      and ($10::text[] is null or f.state=any($10)) and $11::text[] is null
                    union all
                    select 'ForecastEac', 'EAC', trim(p.currency_code), f.eac_amount, 1, f.created_at
                    from scoped p join lateral (
                        select * from business_projects.project_forecast where tenant_id=$1 and project_id=p.id and state='Approved'
                        order by version_no desc limit 1
                    ) f on true where $5 and p.currency_code is not null
                      and ($7::date is null or f.created_at::date >= $7) and ($8::date is null or f.created_at::date <= $8)
                      and ($9::text is null or trim(p.currency_code)=$9)
                      and ($10::text[] is null or f.state=any($10)) and $11::text[] is null
                    union all
                    select 'BillingEligible', 'Eligible', trim(c.currency_code), sum(greatest(c.billable_amount-c.invoiced_amount,0)),
                           count(*)::int, max(c.created_at)
                    from business_projects.project_billable_charge c join scoped p on p.id=c.project_id
                    where c.tenant_id=$1 and $6 and c.state in ('Eligible','Requested','PartiallyInvoiced')
                      and ($7::date is null or c.charge_date >= $7) and ($8::date is null or c.charge_date <= $8)
                      and ($9::text is null or trim(c.currency_code)=$9)
                      and ($10::text[] is null or c.state=any($10)) and ($11::text[] is null or c.id::text=any($11))
                      and ($12::text[] is null or 'projects'=any($12))
                      and ($13::text[] is null or ('projects:' || c.id::text)=any($13))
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
            command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
            command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
            command.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode.Trim().ToUpperInvariant());
            command.Parameters.AddWithValue(scope.States is null ? DBNull.Value : scope.States.ToArray());
            command.Parameters.AddWithValue(scope.SourceIds is null ? DBNull.Value : scope.SourceIds.ToArray());
            command.Parameters.AddWithValue(scope.SourceModules is null ? DBNull.Value : scope.SourceModules.ToArray());
            command.Parameters.AddWithValue(scope.SourceReferences is null ? DBNull.Value : scope.SourceReferences
                .Select(reference => $"{reference.SourceModule}:{reference.SourceId}").ToArray());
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
            var sourceReferences = new List<ProjectStatementSourceReference>();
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
                    join business_projects.project_billable_charge c on c.tenant_id=a.tenant_id and c.id=a.charge_id
                    where a.tenant_id=$1 and p.legal_entity_id=$2 and r.project_id=$3 and a.invoice_id is not null and a.allocated_amount>0
                      and ($4::date is null or c.charge_date >= $4) and ($5::date is null or c.charge_date <= $5)
                      and ($6::text is null or trim(r.currency_code)=$6)
                      and ($7::text[] is null or c.state=any($7)) and ($8::text[] is null or c.id::text=any($8))
                      and ($9::text[] is null or ('projects:' || c.id::text)=any($9))
                    group by a.invoice_id,r.currency_code order by a.invoice_id limit 501
                    """, context.Connection, context.Transaction);
                links.Parameters.AddWithValue(tenantId.Value);
                links.Parameters.AddWithValue(legalEntityId);
                links.Parameters.AddWithValue(projectId);
                links.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
                links.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
                links.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode.Trim().ToUpperInvariant());
                links.Parameters.AddWithValue(scope.States is null ? DBNull.Value : scope.States.ToArray());
                links.Parameters.AddWithValue(scope.SourceIds is null ? DBNull.Value : scope.SourceIds.ToArray());
                links.Parameters.AddWithValue(scope.SourceReferences is null ? DBNull.Value : scope.SourceReferences
                    .Select(reference => $"{reference.SourceModule}:{reference.SourceId}").ToArray());
                await using var linkReader = await links.ExecuteReaderAsync(token);
                while (await linkReader.ReadAsync(token)) invoiceLinks.Add(new(linkReader.GetGuid(0), linkReader.GetString(1), linkReader.GetDecimal(2)));
            }
            if (includeCosts || includeBilling)
            {
                await using var ownerReferences = new NpgsqlCommand("""
                    with scoped as (select id from business_projects.project
                      where tenant_id=$1 and legal_entity_id=$2 and id=$3)
                    select distinct source_module,source_id from (
                      select c.source_module,c.source_id from business_projects.project_cost_fact c
                      join scoped p on p.id=c.project_id
                      where c.tenant_id=$1 and $4 and ($9::text[] is null or c.source_module=any($9))
                        and c.state='Finalized'
                        and ($5::date is null or c.fact_date >= $5) and ($6::date is null or c.fact_date <= $6)
                        and ($7::text is null or trim(c.base_currency)=$7)
                      union
                      select c.source_module,c.source_id from business_projects.project_commitment c
                      join scoped p on p.id=c.project_id
                      where c.tenant_id=$1 and $4 and ($9::text[] is null or c.source_module=any($9))
                        and c.state in ('Open','PartiallyActualized') and c.open_amount>0
                        and ($5::date is null or c.commitment_date >= $5) and ($6::date is null or c.commitment_date <= $6)
                        and ($7::text is null or trim(c.currency_code)=$7)
                      union
                      select 'projects'::text,c.id::text from business_projects.project_billable_charge c
                      join scoped p on p.id=c.project_id
                      where c.tenant_id=$1 and $8 and ($9::text[] is null or 'projects'=any($9))
                        and c.state in ('Eligible','Requested','PartiallyInvoiced')
                        and greatest(c.billable_amount-c.invoiced_amount,0)>0
                        and ($5::date is null or c.charge_date >= $5) and ($6::date is null or c.charge_date <= $6)
                        and ($7::text is null or trim(c.currency_code)=$7)
                    ) owner_sources order by source_module,source_id
                    """, context.Connection, context.Transaction);
                ownerReferences.Parameters.AddWithValue(tenantId.Value);
                ownerReferences.Parameters.AddWithValue(legalEntityId);
                ownerReferences.Parameters.AddWithValue(projectId);
                ownerReferences.Parameters.AddWithValue(includeCosts);
                ownerReferences.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
                ownerReferences.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
                ownerReferences.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode.Trim().ToUpperInvariant());
                ownerReferences.Parameters.AddWithValue(includeBilling);
                ownerReferences.Parameters.AddWithValue(scope.SourceModules is null ? DBNull.Value : scope.SourceModules.ToArray());
                await using var referenceReader = await ownerReferences.ExecuteReaderAsync(token);
                while (await referenceReader.ReadAsync(token))
                    sourceReferences.Add(new(referenceReader.GetString(0), referenceReader.GetString(1)));
            }
            return new(projectId, legalEntityId, readAt.Value, values, values.Any(value => value.Kind == "ForecastEac"),
                invoiceLinks.Take(500).ToArray(), invoiceLinks.Count <= 500, hasCorrections, sourceReferences);
        }, cancellationToken);
    }

    public Task<ProjectStatementSourcePage?> ReadStatementSourcesAsync(TenantId tenantId, Guid legalEntityId,
        Guid projectId, Guid actorId, Guid membershipId, string kind, string category, string currencyCode,
        int page, int pageSize, CancellationToken cancellationToken = default) =>
        ReadStatementSourcesScopedAsync(tenantId, legalEntityId, projectId, actorId, membershipId, kind, category,
            currencyCode, page, pageSize, new(), cancellationToken);

    public async Task<ProjectStatementSourcePage?> ReadStatementSourcesScopedAsync(TenantId tenantId, Guid legalEntityId,
        Guid projectId, Guid actorId, Guid membershipId, string kind, string category, string currencyCode,
        int page, int pageSize, ProjectStatementScope scope, CancellationToken cancellationToken = default)
    {
        var permission = kind switch
        {
            "ActualCost" or "OpenCommitment" => "projects.cost.read",
            "ForecastEtc" or "ForecastEac" => "projects.forecast.read",
            "BillingEligible" => "projects.billing.read",
            _ => throw new ArgumentException("Unsupported project statement source kind.", nameof(kind))
        };
        if (!await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, "projects.read", cancellationToken)
            || !await projects.CanAccessProjectAsync(tenantId, projectId, actorId, membershipId, permission, cancellationToken))
            return null;

        var boundedPage = Math.Clamp(page, 1, int.MaxValue / 100);
        var boundedPageSize = Math.Clamp(pageSize, 1, 100);
        var offset = checked((boundedPage - 1) * boundedPageSize);
        return await coordinator.ExecuteAsync<ProjectStatementSourcePage>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                with scoped as (
                  select id,currency_code from business_projects.project
                  where tenant_id=$1 and legal_entity_id=$2 and id=$3
                ), sources as (
                  select c.id,'ActualCost'::text kind,c.cost_category::text category,trim(c.base_currency)::text currency,
                    c.base_amount amount,c.fact_date effective_date,c.state,c.source_module,c.source_type,c.source_id,null::int version_number
                  from business_projects.project_cost_fact c join scoped p on p.id=c.project_id
                  where c.tenant_id=$1 and c.state='Finalized'
                    and ($9::date is null or c.fact_date >= $9) and ($10::date is null or c.fact_date <= $10)
                    and ($12::text is null or trim(c.base_currency)=$12)
                    and ($13::text[] is null or c.source_id=any($13))
                    and ($15::text[] is null or (c.source_module || ':' || c.source_id)=any($15))
                  union all
                  select c.id,'OpenCommitment','Commitment',trim(c.currency_code),c.open_amount,c.commitment_date,c.state,
                    c.source_module,'Commitment',c.source_id,null::int
                  from business_projects.project_commitment c join scoped p on p.id=c.project_id
                  where c.tenant_id=$1 and c.state in ('Open','PartiallyActualized') and c.open_amount>0
                    and ($9::date is null or c.commitment_date >= $9) and ($10::date is null or c.commitment_date <= $10)
                    and ($12::text is null or trim(c.currency_code)=$12)
                    and ($13::text[] is null or c.source_id=any($13))
                    and ($15::text[] is null or (c.source_module || ':' || c.source_id)=any($15))
                  union all
                  select f.id,'ForecastEtc',case when f.includes_open_commitments then 'Inclusive' else 'Additional' end,
                    trim(p.currency_code),f.etc_amount,f.created_at::date,f.state,'projects','ApprovedForecast',f.id::text,f.version_no
                  from business_projects.project_forecast f join scoped p on p.id=f.project_id
                  where f.tenant_id=$1 and f.state='Approved'
                    and f.version_no=(select max(current.version_no) from business_projects.project_forecast current
                      where current.tenant_id=f.tenant_id and current.project_id=f.project_id and current.state='Approved')
                    and ($9::date is null or f.created_at::date >= $9) and ($10::date is null or f.created_at::date <= $10)
                    and ($12::text is null or trim(p.currency_code)=$12)
                    and $13::text[] is null
                  union all
                  select f.id,'ForecastEac','EAC',trim(p.currency_code),f.eac_amount,f.created_at::date,f.state,
                    'projects','ApprovedForecast',f.id::text,f.version_no
                  from business_projects.project_forecast f join scoped p on p.id=f.project_id
                  where f.tenant_id=$1 and f.state='Approved'
                    and f.version_no=(select max(current.version_no) from business_projects.project_forecast current
                      where current.tenant_id=f.tenant_id and current.project_id=f.project_id and current.state='Approved')
                    and ($9::date is null or f.created_at::date >= $9) and ($10::date is null or f.created_at::date <= $10)
                    and ($12::text is null or trim(p.currency_code)=$12)
                    and $13::text[] is null
                  union all
                  select c.id,'BillingEligible','Eligible',trim(c.currency_code),greatest(c.billable_amount-c.invoiced_amount,0),
                    c.charge_date,c.state,'projects','BillableCharge',c.id::text,null::int
                  from business_projects.project_billable_charge c join scoped p on p.id=c.project_id
                  where c.tenant_id=$1 and c.state in ('Eligible','Requested','PartiallyInvoiced')
                    and greatest(c.billable_amount-c.invoiced_amount,0)>0
                    and ($9::date is null or c.charge_date >= $9) and ($10::date is null or c.charge_date <= $10)
                    and ($12::text is null or trim(c.currency_code)=$12)
                    and ($13::text[] is null or c.id::text=any($13))
                    and ($15::text[] is null or ('projects:' || c.id::text)=any($15))
                )
                select id,kind,category,currency,amount,effective_date,state,source_module,source_type,source_id,version_number
                from sources where kind=$4 and category=$5 and currency=$6 and ($11::text[] is null or state=any($11))
                  and ($14::text[] is null or source_module=any($14))
                order by effective_date desc,id desc limit $7 offset $8
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(projectId);
            command.Parameters.AddWithValue(kind);
            command.Parameters.AddWithValue(category);
            command.Parameters.AddWithValue(currencyCode.Trim().ToUpperInvariant());
            command.Parameters.AddWithValue(boundedPageSize + 1);
            command.Parameters.AddWithValue(offset);
            command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
            command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
            command.Parameters.AddWithValue(scope.States is null ? DBNull.Value : scope.States.ToArray());
            command.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode.Trim().ToUpperInvariant());
            command.Parameters.AddWithValue(scope.SourceIds is null ? DBNull.Value : scope.SourceIds.ToArray());
            command.Parameters.AddWithValue(scope.SourceModules is null ? DBNull.Value : scope.SourceModules.ToArray());
            command.Parameters.AddWithValue(scope.SourceReferences is null ? DBNull.Value : scope.SourceReferences
                .Select(reference => $"{reference.SourceModule}:{reference.SourceId}").ToArray());
            var rows = new List<ProjectStatementSourceFact>(boundedPageSize + 1);
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetDecimal(4), reader.GetFieldValue<DateOnly>(5), reader.GetString(6), reader.GetString(7),
                    reader.GetString(8), reader.GetString(9), reader.IsDBNull(10) ? null : reader.GetInt32(10)));
            var hasMore = rows.Count > boundedPageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            return new(rows, hasMore, boundedPage, boundedPageSize);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectSelectionReference>> SearchAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int limit, CancellationToken cancellationToken = default) =>
        (await SearchPageAsync(tenantId, legalEntityId, actorId, membershipId, search, 1,
            Math.Clamp(limit, 1, 100), cancellationToken)).Items;

    public Task<ProjectSelectionPage> SearchPageAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var boundedPageSize=Math.Clamp(pageSize,1,100);
        var boundedPage=Math.Clamp(page,1,int.MaxValue/boundedPageSize);
        var offset=checked((boundedPage-1)*boundedPageSize);
        return coordinator.ExecuteAsync<ProjectSelectionPage>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                select p.id,p.project_number,p.name,p.lifecycle_state from business_projects.project p
                where p.tenant_id=$1 and p.legal_entity_id=$2
                  and ($5::text is null or position(lower($5) in lower(p.name))>0 or position(lower($5) in lower(p.project_number))>0)
                  and (exists(select 1 from business_projects.project_team_member t where t.tenant_id=p.tenant_id and t.project_id=p.id
                         and t.user_id=$3 and t.active_from<=current_date and (t.active_to is null or t.active_to>=current_date))
                       or exists(select 1 from platform.membership_role_assignment a join platform.role_permission r
                         on r.tenant_id=a.tenant_id and r.role_id=a.role_id where a.tenant_id=p.tenant_id and a.membership_id=$4
                         and r.permission_code='projects.read' and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=p.legal_entity_id))))
                order by p.project_number,p.id limit $6 offset $7
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(actorId);
            command.Parameters.AddWithValue(membershipId);
            command.Parameters.AddWithValue(string.IsNullOrWhiteSpace(search) ? (object)DBNull.Value : search.Trim()[..Math.Min(search.Trim().Length, 100)]);
            command.Parameters.AddWithValue(boundedPageSize+1);
            command.Parameters.AddWithValue(offset);
            var items = new List<ProjectSelectionReference>(boundedPageSize+1);
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            var hasMore=items.Count>boundedPageSize;
            if(hasMore) items.RemoveAt(items.Count-1);
            return new ProjectSelectionPage(items,boundedPage,boundedPageSize,hasMore);
        }, cancellationToken);
    }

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
