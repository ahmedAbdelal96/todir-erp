using Npgsql;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Shared.Primitives.Identifiers;

namespace Modules.Support.Repositories;

/// <summary>Reads Support source facts for reproducible, tenant-scoped metrics and drill-through.</summary>
public sealed class SupportAnalyticsRepository(NpgsqlDataSource dataSource)
{
    private const int MaximumPageSize = 100;
    private static readonly Dictionary<string, string> MetricDefinitions = new(StringComparer.Ordinal)
    {
        ["casesCreated"] = "Cases created in the requested UTC interval.",
        ["casesResolved"] = "Cases resolved or closed in the requested UTC interval.",
        ["openBacklog"] = "Cases in New or Open status within the requested creation scope.",
        ["firstResponseAverageSeconds"] = "Average elapsed seconds from case creation to the first customer-visible agent response; cases without a response are excluded.",
        ["resolutionAverageSeconds"] = "Average elapsed seconds from case creation to resolution or closure; unresolved cases are excluded.",
        ["firstResponseSlaMetPercent"] = "Customer-visible first-response SLA met percentage among cases with a persisted first-response SLA deadline.",
        ["resolutionSlaMetPercent"] = "Resolution SLA met percentage among cases with a persisted resolution SLA deadline.",
        ["firstResponseBreaches"] = "Cases whose persisted first-response SLA is breached.",
        ["resolutionBreaches"] = "Cases whose persisted resolution SLA is breached.",
        ["historicalSlaUnknown"] = "Cases without persisted SLA evidence; imported history is never inferred as met or breached.",
        ["csatAverage"] = "Average submitted CSAT score for cases in the requested creation scope.",
        ["reopenRatePercent"] = "Cases with a reopen transition from Resolved or Closed divided by cases created in scope.",
        ["escalationRatePercent"] = "Cases with an escalation created in scope divided by cases created in scope.",
        ["firstContactResolutionPercent"] = "Cases resolved or closed without a handoff or reopen within seven days of resolution, divided by resolved cases."
    };

    public async Task<SupportReportSummaryView> GetSummaryAsync(TenantId tenantId, SupportReportRequest request, CancellationToken ct)
    {
        ValidateRange(request.From, request.To);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var scope = BuildScope("c", tenantId, request, out var parameters);
        await using var command = new NpgsqlCommand($"""
            with scoped as (
                select c.* from business_support.support_case c
                where {scope}
            )
            select
                count(*)::int,
                coalesce(sum(case when coalesce(c.resolved_at,c.closed_at) >= $2 and coalesce(c.resolved_at,c.closed_at) < $3 then 1 else 0 end),0)::int,
                coalesce(sum(case when c.status in ('New','Open') then 1 else 0 end),0)::int,
                coalesce(avg(case when s.first_response_at is not null then extract(epoch from (s.first_response_at - c.created_at)) end)::numeric,0),
                coalesce(avg(case when coalesce(c.resolved_at,c.closed_at) is not null then extract(epoch from (coalesce(c.resolved_at,c.closed_at) - c.created_at)) end)::numeric,0),
                coalesce((100.0 * sum(case when s.first_response_due_at is not null and s.first_response_at is not null and not s.first_response_breached then 1 else 0 end)
                    / nullif(sum(case when s.first_response_due_at is not null then 1 else 0 end),0))::numeric,0),
                coalesce((100.0 * sum(case when s.resolution_due_at is not null and coalesce(c.resolved_at,c.closed_at) is not null and not s.resolution_breached then 1 else 0 end)
                    / nullif(sum(case when s.resolution_due_at is not null then 1 else 0 end),0))::numeric,0),
                coalesce(sum(case when s.first_response_breached then 1 else 0 end),0)::int,
                coalesce(sum(case when s.resolution_breached then 1 else 0 end),0)::int,
                coalesce(sum(case when s.id is null then 1 else 0 end),0)::int,
                coalesce(avg(csat.score)::numeric,0),
                coalesce((100.0 * sum(case when exists (
                    select 1 from business_support.support_case_state_history h
                    where h.tenant_id=c.tenant_id and h.case_id=c.id and h.occurred_at >= $2 and h.occurred_at < $3
                      and h.to_status='Open' and h.from_status in ('Resolved','Closed')) then 1 else 0 end)
                    / nullif(count(*),0))::numeric,0),
                coalesce((100.0 * sum(case when exists (
                    select 1 from business_support.support_escalation e
                    where e.tenant_id=c.tenant_id and e.case_id=c.id and e.created_at >= $2 and e.created_at < $3) then 1 else 0 end)
                    / nullif(count(*),0))::numeric,0),
                coalesce((100.0 * sum(case when coalesce(c.resolved_at,c.closed_at) is not null and not exists (
                    select 1 from business_support.support_handoff h
                    where h.tenant_id=c.tenant_id and h.case_id=c.id and h.created_at >= coalesce(c.resolved_at,c.closed_at)
                      and h.created_at < coalesce(c.resolved_at,c.closed_at) + interval '7 days') and not exists (
                    select 1 from business_support.support_case_state_history rh
                    where rh.tenant_id=c.tenant_id and rh.case_id=c.id and rh.to_status='Open'
                      and rh.occurred_at >= coalesce(c.resolved_at,c.closed_at) and rh.occurred_at < coalesce(c.resolved_at,c.closed_at) + interval '7 days') then 1 else 0 end)
                    / nullif(sum(case when coalesce(c.resolved_at,c.closed_at) is not null then 1 else 0 end),0))::numeric,0)
            from scoped c
            left join business_support.support_case_sla s on s.tenant_id=c.tenant_id and s.case_id=c.id
            left join business_support.support_case_csat csat on csat.tenant_id=c.tenant_id and csat.case_id=c.id
            """, connection, transaction);
        AddParameters(command, parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.report_unavailable");
        var metrics = new List<SupportReportMetricView>
        {
            Metric("casesCreated", reader.GetInt32(0), "count"),
            Metric("casesResolved", reader.GetInt32(1), "count"),
            Metric("openBacklog", reader.GetInt32(2), "count"),
            Metric("firstResponseAverageSeconds", reader.GetDecimal(3), "seconds"),
            Metric("resolutionAverageSeconds", reader.GetDecimal(4), "seconds"),
            Metric("firstResponseSlaMetPercent", reader.GetDecimal(5), "percent"),
            Metric("resolutionSlaMetPercent", reader.GetDecimal(6), "percent"),
            Metric("firstResponseBreaches", reader.GetInt32(7), "count"),
            Metric("resolutionBreaches", reader.GetInt32(8), "count"),
            Metric("historicalSlaUnknown", reader.GetInt32(9), "count"),
            Metric("csatAverage", reader.GetDecimal(10), "score"),
            Metric("reopenRatePercent", reader.GetDecimal(11), "percent"),
            Metric("escalationRatePercent", reader.GetDecimal(12), "percent"),
            Metric("firstContactResolutionPercent", reader.GetDecimal(13), "percent")
        };
        await reader.CloseAsync();
        var dimensions = await ReadDimensionsAsync(connection, transaction, tenantId, request, ct);
        await transaction.CommitAsync(ct);
        return new(request.From, request.To, "Tenant-scoped UTC interval; case-created scope unless the metric definition states otherwise.", metrics, dimensions);
    }

    public async Task<SupportReportDrillThroughView> DrillThroughAsync(TenantId tenantId, string metricCode, SupportReportRequest request, int page, int pageSize, CancellationToken ct)
    {
        ValidateRange(request.From, request.To);
        if (!MetricDefinitions.ContainsKey(metricCode)) throw new SupportException("support.report_metric_invalid");
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaximumPageSize);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var scope = BuildScope("c", tenantId, request, out var parameters);
        var metricPredicate = MetricPredicate(metricCode);
        await using var command = new NpgsqlCommand($"""
            with scoped as (
                select c.* from business_support.support_case c
                where {scope}
            ), selected as (
                select c.*, s.first_response_breached, s.resolution_breached, s.id as sla_id,
                       row_number() over (order by c.created_at,c.id) as result_number
                from scoped c
                left join business_support.support_case_sla s on s.tenant_id=c.tenant_id and s.case_id=c.id
                where {metricPredicate}
            )
            select id,case_number,subject,status,channel,customer_party_id,assigned_agent_id,created_at,
                   coalesce(resolved_at,closed_at),
                   case when sla_id is null then 'Unknown / Not Imported'
                        when first_response_breached or resolution_breached then 'Breached'
                        when status in ('Resolved','Closed') then 'Completed' else 'Tracked' end,
                   count(*) over()::int
            from selected
            order by result_number
            offset $4 limit $5
            """, connection, transaction);
        AddParameters(command, parameters);
        command.Parameters.AddWithValue(Math.Max(0, (page - 1) * pageSize));
        command.Parameters.AddWithValue(pageSize);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<SupportReportCaseView>();
        var total = 0;
        while (await reader.ReadAsync(ct))
        {
            total = reader.GetInt32(10);
            items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), Enum.Parse<SupportCaseStatus>(reader.GetString(3)), Enum.Parse<SupportChannel>(reader.GetString(4)), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7), reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8), metricCode, reader.GetString(9)));
        }
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return new(metricCode, page, pageSize, total, items);
    }

    private static string MetricPredicate(string metricCode) => metricCode switch
    {
        "casesCreated" => "true",
        "casesResolved" => "coalesce(c.resolved_at,c.closed_at) >= $2 and coalesce(c.resolved_at,c.closed_at) < $3",
        "openBacklog" => "c.status in ('New','Open')",
        "firstResponseAverageSeconds" => "exists (select 1 from business_support.support_message m where m.tenant_id=c.tenant_id and m.case_id=c.id and m.visibility='Customer' and m.author_type='Agent')",
        "resolutionAverageSeconds" => "coalesce(c.resolved_at,c.closed_at) is not null",
        "firstResponseSlaMetPercent" => "s.first_response_due_at is not null",
        "resolutionSlaMetPercent" => "s.resolution_due_at is not null",
        "firstResponseBreaches" => "s.first_response_breached",
        "resolutionBreaches" => "s.resolution_breached",
        "historicalSlaUnknown" => "s.id is null",
        "csatAverage" => "exists (select 1 from business_support.support_case_csat cs where cs.tenant_id=c.tenant_id and cs.case_id=c.id)",
        "reopenRatePercent" => "exists (select 1 from business_support.support_case_state_history h where h.tenant_id=c.tenant_id and h.case_id=c.id and h.occurred_at >= $2 and h.occurred_at < $3 and h.to_status='Open' and h.from_status in ('Resolved','Closed'))",
        "escalationRatePercent" => "exists (select 1 from business_support.support_escalation e where e.tenant_id=c.tenant_id and e.case_id=c.id and e.created_at >= $2 and e.created_at < $3)",
        "firstContactResolutionPercent" => "coalesce(c.resolved_at,c.closed_at) is not null and not exists (select 1 from business_support.support_handoff h where h.tenant_id=c.tenant_id and h.case_id=c.id and h.created_at >= coalesce(c.resolved_at,c.closed_at) and h.created_at < coalesce(c.resolved_at,c.closed_at) + interval '7 days') and not exists (select 1 from business_support.support_case_state_history rh where rh.tenant_id=c.tenant_id and rh.case_id=c.id and rh.to_status='Open' and rh.occurred_at >= coalesce(c.resolved_at,c.closed_at) and rh.occurred_at < coalesce(c.resolved_at,c.closed_at) + interval '7 days')",
        _ => throw new SupportException("support.report_metric_invalid")
    };

    private static async Task<IReadOnlyCollection<SupportReportDimensionView>> ReadDimensionsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, SupportReportRequest request, CancellationToken ct)
    {
        var scope = BuildScope("c", tenantId, request, out var parameters);
        await using var command = new NpgsqlCommand($"""
            with scoped as (select c.* from business_support.support_case c where {scope})
            select 'channel',channel,count(*)::int from scoped group by channel
            union all select 'category',coalesce(category_code_snapshot,'Unclassified'),count(*)::int from scoped group by coalesce(category_code_snapshot,'Unclassified')
            union all select 'queue',coalesce(q.name,'Unassigned'),count(*)::int from scoped c left join business_support.support_queue q on q.tenant_id=c.tenant_id and q.id=c.assigned_queue_id group by coalesce(q.name,'Unassigned')
            order by 1,2
            """, connection, transaction);
        AddParameters(command, parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportReportDimensionView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetString(0), reader.GetString(1), reader.GetInt32(2)));
        await reader.CloseAsync();
        return result;
    }

    private static SupportReportMetricView Metric(string code, decimal value, string unit) => new(code, MetricDefinitions[code], value, unit, unit == "count" ? decimal.ToInt32(value) : null);
    private static SupportReportMetricView Metric(string code, int value, string unit) => new(code, MetricDefinitions[code], value, unit, unit == "count" ? value : null);

    private static string BuildScope(string alias, TenantId tenantId, SupportReportRequest request, out List<object?> parameters)
    {
        parameters = [tenantId.Value, request.From, request.To];
        var clauses = new List<string> { $"{alias}.tenant_id=$1", $"{alias}.created_at >= $2", $"{alias}.created_at < $3" };
        if (request.QueueId is { } queueId) { parameters.Add(queueId); clauses.Add($"{alias}.assigned_queue_id = ${parameters.Count}"); }
        if (!string.IsNullOrWhiteSpace(request.CategoryCode)) { parameters.Add(request.CategoryCode.Trim()); clauses.Add($"{alias}.category_code_snapshot = ${parameters.Count}"); }
        if (request.Status is { } status) { parameters.Add(status.ToString()); clauses.Add($"{alias}.status = ${parameters.Count}"); }
        return string.Join(" and ", clauses);
    }

    private static void AddParameters(NpgsqlCommand command, List<object?> parameters)
    {
        for (var i = 0; i < parameters.Count; i++) command.Parameters.AddWithValue(parameters[i] ?? DBNull.Value);
    }

    private static void ValidateRange(DateTimeOffset from, DateTimeOffset to)
    {
        if (from >= to || to - from > TimeSpan.FromDays(366)) throw new SupportException("support.report_range_invalid");
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(ct);
    }
}
