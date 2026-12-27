using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Core.Transactions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Contracts.Purchasing;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed record ConstructionStatementValue(string Kind, string Category, string? CurrencyCode, decimal Amount,
    int SourceCount, DateTimeOffset? SourceUpdatedAt, string SourceModule);
public sealed record ConstructionStatement(Guid ProjectId, Guid LegalEntityId, DateTimeOffset ReadAt, string Coverage,
    IReadOnlyList<ConstructionStatementValue> Values, IReadOnlyList<string> Issues, bool IsStale = false,
    IReadOnlyList<ConstructionContractStatement>? Contracts = null,
    IReadOnlyList<ConstructionSiteExpenseStatementSource>? SiteExpenses = null,
    IReadOnlyList<ConstructionSiteAdvanceStatementSource>? SiteAdvances = null,
    IReadOnlyList<ConstructionInvoiceStatementSource>? InvoiceSources = null,
    IReadOnlyList<ConstructionInvoiceStatementSource>? SupplierInvoiceSources = null,
    IReadOnlyList<ConstructionFundingPaymentStatementSource>? FundingPayments = null,
    IReadOnlyList<ConstructionInventoryOperationStatementSource>? InventoryOperations = null,
    IReadOnlyList<ConstructionActivityStatementSource>? OperationalActivities = null);
public sealed record ConstructionInvoiceStatementSource(Guid InvoiceId, string DisplayNumber, string CurrencyCode,
    DateOnly InvoiceDate, decimal InvoicedAmount, decimal SettledAmount, decimal OpenAmount, int SourceCount,
    IReadOnlyList<ConstructionInvoiceApplicationStatementSource>? Applications = null);
public sealed record ConstructionInvoiceApplicationStatementSource(Guid PaymentId, string PaymentNumber,
    string CurrencyCode, decimal AppliedAmount, DateTimeOffset AppliedAt);
public sealed record ConstructionSiteExpenseStatementSource(Guid LinkId, Guid SiteId, string SiteName, Guid ExpenseId,
    string MerchantName, DateOnly ExpenseDate, decimal Amount, string CurrencyCode, string State, long Version);
public sealed record ConstructionSiteAdvanceStatementSource(Guid LinkId, Guid SiteId, string SiteName, Guid AdvanceId,
    string Purpose, decimal Amount, decimal IssuedAmount, decimal AppliedAmount, decimal ReturnedAmount,
    string CurrencyCode, string State, long Version, Guid? IssuancePaymentId);
public sealed record ConstructionFundingPaymentStatementSource(Guid FundingId, Guid? SiteId, Guid PaymentId,
    string FundingKind, string PaymentNumber, string Direction, DateOnly PaymentDate, decimal Amount,
    decimal ProjectAllocatedAmount, string CurrencyCode);
public sealed record ConstructionInventoryOperationStatementSource(Guid OperationId, string OperationType,
    DateOnly? OperationalDate, string Status, string SourceModule, Guid? SourceDocumentId, decimal Quantity,
    decimal? ValuationAmount, string? CurrencyCode, bool IsReversal);
public sealed record ConstructionActivityStatementSource(Guid ActivityId, Guid SiteId, string SiteName, string ActivityName,
    string ActivityType, DateOnly OccurredOn, decimal Quantity, string? SourceReference);
public sealed record ConstructionContractStatement(Guid ContractId, string Number, string Name, string Direction, Guid PartyId,
    string CurrencyCode, decimal? ContractValue, decimal CertifiedGross, decimal CertifiedNet);
public sealed record ConstructionPortfolioFinancialValue(string Direction, string CurrencyCode, decimal? ContractValue,
    decimal CertifiedGross, decimal CertifiedNet);
public sealed record ConstructionPortfolioItem(Guid ProjectId, string Number, string Name, string State, int Sites,
    int ActivePackages, int RecordedActivities, int CertifiedDocuments, bool FinancialAccess = false,
    IReadOnlyList<ConstructionPortfolioFinancialValue>? FinancialValues = null);

public static class ConstructionStatementsExtensions
{
    public static IServiceCollection AddConstructionStatements(this IServiceCollection services)
    {
        services.AddMemoryCache();
        return services.AddSingleton<ConstructionStatements>();
    }

    public static WebApplication MapConstructionStatements(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/statements", async (
            Guid legalEntityId, Guid projectId, bool? refresh, HttpContext http, ConstructionStatements statements,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
                || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership)
                || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Results.Unauthorized();
            if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var selectedEntity) && selectedEntity != legalEntityId)
                return Results.Forbid();
            var tenant = new TenantId(tenantValue);
            var subject = await subjects.LoadAsync(tenant, membership, ct);
            if (subject is null) return Results.Unauthorized();
            bool Allowed(string permission) => authorizer.Authorize(subject, permission,
                PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId)))
                || authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant));
            if (!Allowed("construction.statement.read") || !Allowed("projects.read")) return Results.Forbid();
            var permissions = new ConstructionStatementPermissions(Allowed("construction.finance.read"),
                Allowed("projects.cost.read"), Allowed("projects.forecast.read"), Allowed("projects.billing.read"),
                Allowed("subledger.statement.read"), Allowed("expenses.read") || Allowed("expenses.audit.read"),
                Allowed("purchasing.po.read") && Allowed("invoicing.supplier_invoice.read"), Allowed("payments.read"),
                Allowed("inventory.history.read"), Allowed("inventory.cost.read"), Allowed("construction.execution.read"));
            var result = await statements.ReadAsync(tenant, legalEntityId, projectId, actor, membership, permissions, refresh == true, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireModuleRead("construction", "construction.statement.read");
        group.MapGet("/statement-sources", async (
            Guid legalEntityId, Guid projectId, string kind, string category, string currencyCode, int? page, int? pageSize,
            HttpContext http, IProjectStatementReader projects, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (kind is not ("ActualCost" or "OpenCommitment" or "ForecastEtc" or "ForecastEac" or "BillingEligible")
                || string.IsNullOrWhiteSpace(category) || category.Length > 100
                || currencyCode.Length != 3 || currencyCode.Any(c => !char.IsAsciiLetter(c))) return Results.BadRequest();
            if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
                || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership)
                || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Results.Unauthorized();
            if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var selectedEntity) && selectedEntity != legalEntityId)
                return Results.Forbid();
            var tenant = new TenantId(tenantValue);
            var subject = await subjects.LoadAsync(tenant, membership, ct);
            if (subject is null) return Results.Unauthorized();
            bool Allowed(string permission) => authorizer.Authorize(subject, permission,
                PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId)))
                || authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant));
            if (!Allowed("construction.statement.read") || !Allowed("projects.read") || !Allowed("construction.finance.read"))
                return Results.Forbid();
            var sourcePermission = kind switch
            {
                "ActualCost" or "OpenCommitment" => "projects.cost.read",
                "BillingEligible" => "projects.billing.read",
                _ => "projects.forecast.read"
            };
            if (!Allowed(sourcePermission)) return Results.Forbid();
            var sources = await projects.ReadStatementSourcesAsync(tenant, legalEntityId, projectId, actor, membership,
                kind, category, currencyCode, page ?? 1, pageSize ?? 25, ct);
            return sources is null ? Results.NotFound() : Results.Ok(sources);
        }).RequireModuleRead("construction", "construction.statement.read");
        group.MapGet("/portfolio", async (Guid legalEntityId, string? search, HttpContext http,
            ConstructionStatements statements, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
                || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership)
                || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Results.Unauthorized();
            if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var selectedEntity) && selectedEntity != legalEntityId)
                return Results.Forbid();
            var tenant = new TenantId(tenantValue);
            var subject = await subjects.LoadAsync(tenant, membership, ct);
            if (subject is null) return Results.Unauthorized();
            bool Allowed(string permission) => authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId)))
                || authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant));
            if (!Allowed("construction.statement.read") || !Allowed("projects.read")) return Results.Forbid();
            return Results.Ok(await statements.PortfolioAsync(tenant, legalEntityId, actor, membership, search,
                Allowed("construction.finance.read"), ct));
        }).RequireModuleRead("construction", "construction.statement.read");
        return app;
    }
}

public sealed record ConstructionStatementPermissions(bool Finance, bool Costs, bool Forecast, bool Billing, bool Subledger,
    bool ExpenseSources = false, bool Purchasing = false, bool Payments = false, bool InventoryHistory = false,
    bool InventoryCosts = false, bool Execution = false);

public sealed class ConstructionStatements(ITransactionCoordinator coordinator, IProjectStatementReader projects,
    ISubledgerInvoiceStatementReader subledger, IPurchasingReadCapabilities purchasing, IMemoryCache cache,
    Shared.Contracts.Expenses.IExpenseConstructionSourceReader? expenseSources = null,
    Shared.Contracts.Payments.ICompletedPaymentSourceReader? payments = null,
    Shared.Contracts.Inventory.IInventoryCapabilities? inventory = null)
{
    public async Task<ConstructionStatement?> ReadAsync(TenantId tenant, Guid entity, Guid project, Guid actor,
        Guid membership, ConstructionStatementPermissions permissions, bool refresh, CancellationToken ct)
    {
        // Recheck project access even for a cached result so revoked access takes effect immediately.
        if (await projects.FindAsync(tenant, entity, project, actor, membership, ct) is null) return null;
        var key = (nameof(ConstructionStatements), tenant.Value, entity, project, actor, membership, permissions);
        if (!refresh && cache.TryGetValue<ConstructionStatement>(key, out var cached) && cached is not null)
            return cached with { IsStale = DateTimeOffset.UtcNow - cached.ReadAt > TimeSpan.FromMinutes(2) };
        var result = await RefreshAsync(tenant, entity, project, actor, membership, permissions, ct);
        if (result is not null) cache.Set(key, result, TimeSpan.FromMinutes(15));
        return result;
    }

    public async Task<IReadOnlyList<ConstructionPortfolioItem>> PortfolioAsync(TenantId tenant, Guid entity, Guid actor,
        Guid membership, string? search, bool financialAccess, CancellationToken ct)
    {
        var projectsInScope = await projects.SearchAsync(tenant, entity, actor, membership, search, 100, ct);
        if (projectsInScope.Count == 0) return [];
        var counts = await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
            {
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
            }
            await using var command = new NpgsqlCommand("""
                with docs as (
                  select project_id, count(*) filter(where kind='work-packages' and state='Active')::int packages,
                    count(*) filter(where kind='activities' and state in ('Recorded','Completed'))::int activities,
                    count(*) filter(where kind='certificates' and state='Certified')::int certificates, count(*)::int total
                  from business_construction.construction_document
                  where tenant_id=$1 and legal_entity_id=$2 and project_id=any($3) group by project_id
                ), sites as (
                  select project_id,count(*)::int total from business_construction.construction_site
                  where tenant_id=$1 and legal_entity_id=$2 and project_id=any($3) and state<>'Cancelled' group by project_id
                )
                select p.id,coalesce(s.total,0),coalesce(d.packages,0),coalesce(d.activities,0),coalesce(d.certificates,0),coalesce(d.total,0)
                from unnest($3::uuid[]) p(id) left join sites s on s.project_id=p.id left join docs d on d.project_id=p.id
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(projectsInScope.Select(p => p.Id).ToArray());
            var result = new Dictionary<Guid, (int Sites, int Packages, int Activities, int Certificates, int Documents)>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) result[reader.GetGuid(0)] = (reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5));
            return result;
        }, ct);
        var financial = financialAccess ? await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
            {
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
            }
            await using var command = new NpgsqlCommand("""
                with contracts as (
                  select d.project_id,r.direction,trim(r.currency_code) currency_code,
                    case when bool_and(l.amount is not null) then sum(l.amount) else null end contract_value
                  from business_construction.construction_document d
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.id and r.revision=d.revision
                  join business_construction.contract_line l on l.tenant_id=r.tenant_id and l.legal_entity_id=r.legal_entity_id
                    and l.document_id=r.document_id and l.revision=r.revision
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=any($3)
                    and d.kind='contracts' and d.state in ('Active','Completed','Terminated','Closed')
                  group by d.project_id,r.direction,r.currency_code
                ), certified as (
                  select d.project_id,r.direction,trim(r.currency_code) currency_code,
                    sum(c.gross_amount) certified_gross,sum(c.net_amount) certified_net
                  from business_construction.construction_document d
                  join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=any($3) and d.state='Certified'
                  group by d.project_id,r.direction,r.currency_code
                )
                select coalesce(c.project_id,s.project_id),coalesce(c.direction,s.direction),coalesce(c.currency_code,s.currency_code),
                  c.contract_value,coalesce(s.certified_gross,0),coalesce(s.certified_net,0)
                from contracts c full join certified s using(project_id,direction,currency_code)
                order by 1,2,3
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(projectsInScope.Select(p => p.Id).ToArray());
            var result = new Dictionary<Guid, List<ConstructionPortfolioFinancialValue>>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var projectId = reader.GetGuid(0);
                if (!result.TryGetValue(projectId, out var values)) result[projectId] = values = [];
                values.Add(new(reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                    reader.GetDecimal(4), reader.GetDecimal(5)));
            }
            return result;
        }, ct) : null;
        return projectsInScope.Where(p => counts.TryGetValue(p.Id, out var n) && (n.Sites > 0 || n.Documents > 0)).Select(p =>
        {
            var n = counts.GetValueOrDefault(p.Id);
            return new ConstructionPortfolioItem(p.Id, p.Number, p.Name, p.State, n.Sites, n.Packages, n.Activities, n.Certificates,
                financialAccess, financial?.GetValueOrDefault(p.Id) ?? (financialAccess ? [] : null));
        }).ToArray();
    }

    private async Task<ConstructionStatement?> RefreshAsync(TenantId tenant, Guid entity, Guid project, Guid actor,
        Guid membership, ConstructionStatementPermissions permissions, CancellationToken ct)
    {
        var snapshot = await projects.ReadAsync(tenant, entity, project, actor, membership,
            permissions.Finance && permissions.Costs, permissions.Finance && permissions.Forecast,
            permissions.Finance && permissions.Billing, ct);
        if (snapshot is null) return null;

        var values = snapshot.Values.Select(value => new ConstructionStatementValue(value.Kind, value.Category,
            value.CurrencyCode, value.Amount, value.SourceCount, value.SourceUpdatedAt, "projects")).ToList();
        var issues = new List<string>();
        IReadOnlyList<ConstructionInvoiceStatementSource> invoiceSources = [];
        IReadOnlyList<ConstructionInvoiceStatementSource> supplierInvoiceSources = [];
        if (!permissions.Finance) issues.Add("FinancialFiguresRestricted");
        if (permissions.Finance && !permissions.Costs) issues.Add("ProjectCostsRestricted");
        if (permissions.Finance && (!permissions.Forecast || !snapshot.HasApprovedForecast)) issues.Add("ForecastUnavailable");
        if (permissions.Finance && !permissions.Billing) issues.Add("BillingRestricted");
        if (permissions.Finance && permissions.Billing)
        {
            if (!permissions.Subledger) issues.Add("SettlementRestricted");
            if (!permissions.Purchasing) issues.Add("SupplierInvoiceSourceRestricted");
            if (snapshot.HasInvoiceCorrections) issues.Add("InvoiceCorrectionsNotIncluded");
            else if (!snapshot.HasCompleteInvoiceLinks) issues.Add("InvoiceLinkLimit");
            else if (permissions.Subledger && snapshot.InvoiceLinks.Count > 0)
            {
                var receivables = await subledger.ReadAsync(tenant, entity, snapshot.InvoiceLinks, ct);
                if (receivables.MatchedInvoiceCount != snapshot.InvoiceLinks.Count) issues.Add("ReceivableSourceIncomplete");
                values.AddRange(receivables.Values.Select(value => new ConstructionStatementValue(value.Kind, "Receivable",
                    value.CurrencyCode, value.Amount, value.SourceCount, value.SourceUpdatedAt, "subledger")));
                invoiceSources = (receivables.Sources ?? []).Select(source => new ConstructionInvoiceStatementSource(source.InvoiceId,
                    source.DisplayNumber, source.CurrencyCode, source.InvoiceDate, source.InvoicedAmount, source.SettledAmount,
                    source.OpenAmount, source.SourceCount, (receivables.Applications ?? []).Where(application => application.InvoiceId == source.InvoiceId)
                        .Select(application => new ConstructionInvoiceApplicationStatementSource(application.PaymentId,
                            application.PaymentNumber, application.CurrencyCode, application.AppliedAmount, application.AppliedAt)).ToArray())).ToArray();
            }
            if (permissions.Subledger && permissions.Purchasing)
            {
                var linkedSupplierInvoices = await purchasing.ListLinkedProjectInvoicesAsync(tenant, entity, project, ct);
                if (linkedSupplierInvoices.Count > 0)
                {
                    var payables = await subledger.ReadSupplierBillsAsync(tenant, entity, linkedSupplierInvoices.Select(item => item.InvoiceId).ToArray(), ct);
                    if (payables.Count != linkedSupplierInvoices.Count) issues.Add("PayableSourceIncomplete");
                    values.AddRange(payables.GroupBy(item => item.CurrencyCode).Select(group => new ConstructionStatementValue("OpenPayable",
                        "SupplierInvoice", group.Key, group.Sum(item => item.OpenAmount), group.Count(), null, "subledger")));
                    values.AddRange(payables.GroupBy(item => item.CurrencyCode).Select(group => new ConstructionStatementValue("SettledPayable",
                        "SupplierInvoice", group.Key, group.Sum(item => item.SettledAmount), group.Count(), null, "subledger")));
                    supplierInvoiceSources = payables.Select(source => new ConstructionInvoiceStatementSource(source.InvoiceId,
                        source.DisplayNumber, source.CurrencyCode, source.InvoiceDate, source.InvoicedAmount, source.SettledAmount,
                        source.OpenAmount, source.SourceCount)).ToArray();
                }
            }
        }

        var local = await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
            {
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
            }
            await using var command = new NpgsqlCommand("""
                with docs as (
                  select * from business_construction.construction_document
                  where tenant_id=$1 and legal_entity_id=$2 and project_id=$3
                ), values_by_source as (
                  select 'ActivityCount'::text kind,a.kind category,null::text currency,count(*)::numeric amount,
                    count(*)::int source_count,max(d.updated_at) updated_at
                  from docs d join business_construction.activity a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                    and a.document_id=d.id and a.revision=d.revision
                  where d.state in ('Recorded','Completed') group by a.kind
                  union all
                  select 'ContractValue',r.direction,trim(r.currency_code),sum(l.amount),count(distinct d.id)::int,max(d.updated_at)
                  from docs d join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.id and r.revision=d.revision
                  join business_construction.contract_line l on l.tenant_id=r.tenant_id and l.legal_entity_id=r.legal_entity_id
                    and l.document_id=r.document_id and l.revision=r.revision
                  where $4 and d.state in ('Active','Completed','Terminated','Closed') and l.amount is not null
                  group by r.direction,r.currency_code
                  union all
                  select 'ClaimedGross',r.direction,trim(r.currency_code),sum(c.gross_amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state in ('Draft','Issued','Disputed','Certified') group by r.direction,r.currency_code
                  union all
                  select 'RemainingQuantity',l.unit_code,null::text,sum(l.quantity-coalesce(used.quantity,0)-coalesce(opening.quantity,0)),
                    count(*)::int,max(d.updated_at)
                  from docs d join business_construction.contract_line l on l.tenant_id=d.tenant_id and l.legal_entity_id=d.legal_entity_id
                    and l.document_id=d.id and l.revision=d.revision
                  left join lateral (
                    select sum(cl.current_quantity) quantity from docs cd
                    join business_construction.certificate_line cl on cl.tenant_id=cd.tenant_id and cl.legal_entity_id=cd.legal_entity_id
                      and cl.document_id=cd.id and cl.revision=cd.revision
                    where cd.contract_id=d.id and cd.state='Certified' and cl.contract_line_id=l.line_id
                  ) used on true
                  left join lateral (
                    select sum(o.quantity) quantity from docs od
                    join business_construction.opening_row o on o.tenant_id=od.tenant_id and o.legal_entity_id=od.legal_entity_id
                      and o.document_id=od.id and o.revision=od.revision
                    where od.contract_id=d.id and od.state='Applied' and o.kind='CertifiedQuantity' and o.contract_line_id=l.line_id
                  ) opening on true
                  where $4 and d.state in ('Active','Completed','Terminated','Closed') and l.basis in ('UnitRate','TimeRate')
                    and l.quantity is not null and l.unit_code is not null group by l.unit_code
                  union all
                  select 'CertifiedGross',r.direction,trim(r.currency_code),sum(c.gross_amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state='Certified' group by r.direction,r.currency_code
                  union all
                  select 'CertifiedNet',r.direction,trim(r.currency_code),sum(c.net_amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state='Certified' group by r.direction,r.currency_code
                  union all
                  select x.kind,r.direction,trim(r.currency_code),sum(x.amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.certificate_adjustment x on x.tenant_id=c.tenant_id and x.legal_entity_id=c.legal_entity_id
                    and x.document_id=c.document_id and x.revision=c.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state='Certified' group by x.kind,r.direction,r.currency_code
                  union all
                  select case when f.kind='ManagedSpend' then 'ManagedSpend' else 'AllocatedFunding' end,f.kind,trim(f.currency_code),
                    sum(a.amount),count(*)::int,max(d.updated_at)
                  from business_construction.funding_allocation a join business_construction.funding f
                    on f.tenant_id=a.tenant_id and f.legal_entity_id=a.legal_entity_id and f.document_id=a.document_id and f.revision=a.revision
                  join business_construction.construction_document d on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id
                    and d.id=f.document_id and d.revision=f.revision
                  where a.tenant_id=$1 and a.legal_entity_id=$2 and a.project_id=$3 and $4 and d.state in ('Recorded','Completed')
                    and f.kind in ('Receipt','Advance','ManagedSpend')
                  group by f.kind,f.currency_code
                ) select kind,category,currency,amount,source_count,updated_at from values_by_source order by kind,category,currency
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(permissions.Finance);
            var rows = new List<ConstructionStatementValue>();
            await using (var reader = await command.ExecuteReaderAsync(token))
                while (await reader.ReadAsync(token))
                    rows.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                        reader.GetDecimal(3), reader.GetInt32(4), reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5), "construction"));
            var contracts = new List<ConstructionContractStatement>();
            if (permissions.Finance)
            {
                await using var breakdown = new NpgsqlCommand("""
                    select d.id,d.number,d.name,r.direction,r.party_id,trim(r.currency_code),
                      case when l.total_lines=l.priced_lines then l.amount else null end,
                      coalesce(c.gross,0),coalesce(c.net,0)
                    from business_construction.construction_document d
                    join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                      and r.document_id=d.id and r.revision=d.revision
                    left join lateral (
                      select count(*) total_lines,count(amount) priced_lines,sum(amount) amount
                      from business_construction.contract_line x where x.tenant_id=d.tenant_id and x.legal_entity_id=d.legal_entity_id
                        and x.document_id=d.id and x.revision=d.revision
                    ) l on true
                    left join lateral (
                      select sum(x.gross_amount) gross,sum(x.net_amount) net
                      from business_construction.construction_document cd join business_construction.certificate x
                        on x.tenant_id=cd.tenant_id and x.legal_entity_id=cd.legal_entity_id and x.document_id=cd.id and x.revision=cd.revision
                      where cd.tenant_id=d.tenant_id and cd.legal_entity_id=d.legal_entity_id and cd.contract_id=d.id and cd.state='Certified'
                    ) c on true
                    where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$3 and d.kind='contracts'
                      and d.state in ('Active','Completed','Terminated','Closed') order by d.number
                    """, context.Connection, context.Transaction);
                breakdown.Parameters.AddWithValue(tenant.Value);
                breakdown.Parameters.AddWithValue(entity);
                breakdown.Parameters.AddWithValue(project);
                await using var reader = await breakdown.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token))
                    contracts.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetGuid(4),
                        reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetDecimal(6), reader.GetDecimal(7), reader.GetDecimal(8)));
            }
            return (Rows: rows, Contracts: contracts);
        }, ct);
        values.AddRange(local.Rows);
        foreach (var inclusiveEtc in values.Where(value => value.Kind == "ForecastEtc" && value.Category == "Inclusive"))
        {
            var openCommitments = values.Where(value => value.Kind == "OpenCommitment" && value.CurrencyCode == inclusiveEtc.CurrencyCode)
                .Sum(value => value.Amount);
            if (inclusiveEtc.Amount < openCommitments) issues.Add("ForecastCommitmentConflict");
        }
        IReadOnlyList<ConstructionSiteExpenseStatementSource> siteExpenses = [];
        IReadOnlyList<ConstructionSiteAdvanceStatementSource> siteAdvances = [];
        IReadOnlyList<ConstructionFundingPaymentStatementSource> fundingPayments = [];
        IReadOnlyList<ConstructionInventoryOperationStatementSource> inventoryOperations = [];
        IReadOnlyList<ConstructionActivityStatementSource> operationalActivities = [];
        if (permissions.Finance && permissions.ExpenseSources && expenseSources is not null)
        {
            var references = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
                {
                    scope.Parameters.AddWithValue(entity.ToString("D"));
                    await scope.ExecuteNonQueryAsync(token);
                }
                await using var command = new NpgsqlCommand("""
                    select l.id,l.site_id,s.display_name,l.source_id
                    from business_construction.construction_site_owner_source_link l
                    join business_construction.construction_site s on s.tenant_id=l.tenant_id
                      and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                    where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                      and l.source_module='expenses' and l.source_type='expense'
                    order by l.linked_at,l.id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value);
                command.Parameters.AddWithValue(entity);
                command.Parameters.AddWithValue(project);
                var rows = new List<(Guid LinkId, Guid SiteId, string SiteName, Guid ExpenseId)>();
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) rows.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetGuid(3)));
                return rows;
            }, ct);
            var sourceRows = new List<ConstructionSiteExpenseStatementSource>();
            foreach (var reference in references)
            {
                var expense = await expenseSources.FindAsync(tenant, entity, reference.ExpenseId, ct);
                if (expense is null || expense.LegalEntityId != entity || expense.ProjectId != project)
                {
                    issues.Add("ExpenseSourceIncomplete");
                    continue;
                }
                sourceRows.Add(new(reference.LinkId, reference.SiteId, reference.SiteName, expense.ExpenseId,
                    expense.MerchantName, expense.ExpenseDate, expense.Amount, expense.CurrencyCode, expense.State, expense.Version));
            }
            siteExpenses = sourceRows;

            var advanceReferences = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select l.id,l.site_id,s.display_name,l.source_id
                    from business_construction.construction_site_owner_source_link l
                    join business_construction.construction_site s on s.tenant_id=l.tenant_id
                      and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                    where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                      and l.source_module='expenses' and l.source_type='advance'
                    order by l.linked_at,l.id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                var rows = new List<(Guid LinkId,Guid SiteId,string SiteName,Guid AdvanceId)>();
                await using var reader = await command.ExecuteReaderAsync(token);
                while(await reader.ReadAsync(token)) rows.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetString(2),reader.GetGuid(3)));
                return rows;
            }, ct);
            var advanceRows = new List<ConstructionSiteAdvanceStatementSource>();
            foreach(var reference in advanceReferences)
            {
                var advance = await expenseSources.FindAdvanceAsync(tenant,entity,reference.AdvanceId,ct);
                if(advance is null || advance.LegalEntityId!=entity)
                {
                    issues.Add("AdvanceSourceIncomplete");
                    continue;
                }
                advanceRows.Add(new(reference.LinkId,reference.SiteId,reference.SiteName,advance.AdvanceId,advance.Purpose,
                    advance.Amount,advance.IssuedAmount,advance.AppliedAmount,advance.ReturnedAmount,advance.CurrencyCode,
                    advance.State,advance.Version,advance.IssuancePaymentId));
            }
            siteAdvances = advanceRows;
        }
        if (permissions.Finance && permissions.Payments && payments is not null)
        {
            var references = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select f.document_id,d.site_id,f.payment_id,f.kind,f.amount,a.amount,trim(f.currency_code)
                    from business_construction.funding f
                    join business_construction.construction_document d on d.tenant_id=f.tenant_id
                      and d.legal_entity_id=f.legal_entity_id and d.id=f.document_id and d.revision=f.revision
                    join business_construction.funding_allocation a on a.tenant_id=f.tenant_id
                      and a.legal_entity_id=f.legal_entity_id and a.document_id=f.document_id and a.revision=f.revision
                    where f.tenant_id=$1 and f.legal_entity_id=$2 and d.project_id=$3
                      and a.project_id=$3 and d.state in ('Recorded','Completed') and f.payment_id is not null
                    order by f.occurred_on,f.document_id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                var rows = new List<(Guid FundingId,Guid? SiteId,Guid PaymentId,string Kind,decimal Amount,decimal AllocatedAmount,string Currency)>();
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) rows.Add((reader.GetGuid(0),reader.IsDBNull(1)?null:reader.GetGuid(1),reader.GetGuid(2),reader.GetString(3),reader.GetDecimal(4),reader.GetDecimal(5),reader.GetString(6)));
                return rows;
            }, ct);
            var verified = new List<ConstructionFundingPaymentStatementSource>();
            foreach (var reference in references)
            {
                var payment = await payments.FindCompletedPaymentAsync(tenant, entity, reference.PaymentId, ct);
                if (payment is null || payment.LegalEntityId != entity || payment.CurrencyCode != reference.Currency || payment.Amount != reference.Amount
                    || (reference.Kind == "Receipt" ? payment.Direction != "Incoming" : payment.Direction != "Outgoing"))
                {
                    issues.Add("FundingPaymentSourceIncomplete");
                    continue;
                }
                verified.Add(new(reference.FundingId,reference.SiteId,payment.PaymentId,reference.Kind,payment.PaymentNumber,
                    payment.Direction,payment.PaymentDate,payment.Amount,reference.AllocatedAmount,payment.CurrencyCode));
            }
            fundingPayments = verified;
        }
        if (permissions.InventoryHistory && inventory is not null)
        {
            var page = await inventory.ListProjectOperationsAsync(tenant.Value, entity, project, 1, 100, ct);
            if (page.HasMore) issues.Add("InventorySourcePageIncomplete");
            inventoryOperations = page.Items.Select(operation => new ConstructionInventoryOperationStatementSource(
                operation.OperationId, operation.OperationType ?? "StockMovement", operation.OperationalDate, operation.Status,
                operation.SourceModule, operation.SourceDocumentId, operation.BaseQuantity,
                permissions.Finance && permissions.InventoryCosts ? operation.ValuationAmount : null,
                permissions.Finance && permissions.InventoryCosts ? operation.CurrencyCode : null, operation.IsReversal)).ToArray();
            if (inventoryOperations.Any(operation => operation.ValuationAmount is null) && permissions.Finance && permissions.InventoryCosts)
                issues.Add("InventoryValuationIncomplete");
        }
        if (permissions.Execution)
        {
            operationalActivities = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                scope.Parameters.AddWithValue(entity.ToString("D"));
                await scope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select d.id,d.site_id,s.display_name,d.name,a.kind,a.occurred_on,a.quantity,a.source_reference
                    from business_construction.construction_document d
                    join business_construction.activity a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                      and a.document_id=d.id and a.revision=d.revision
                    join business_construction.construction_site s on s.tenant_id=d.tenant_id and s.legal_entity_id=d.legal_entity_id
                      and s.id=d.site_id
                    where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$3 and d.kind='activities'
                      and d.state in ('Recorded','Completed')
                    order by a.occurred_on,d.id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                var rows = new List<ConstructionActivityStatementSource>();
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) rows.Add(new(reader.GetGuid(0),reader.GetGuid(1),reader.GetString(2),reader.GetString(3),
                    reader.GetString(4),reader.GetFieldValue<DateOnly>(5),reader.GetDecimal(6),reader.IsDBNull(7)?null:reader.GetString(7)));
                return rows;
            }, ct);
        }
        // Owner reads are taken separately. Missing links or unapproved policy effects remain visible.
        if (permissions.Finance && local.Rows.Any(value => value.Kind == "ContractValue")) issues.Add("PolicyEffectsNotIncluded");
        if (local.Contracts.Any(c => c.ContractValue is null)) issues.Add("ContractValueIncomplete");
        return new(project, entity, snapshot.ReadAt, issues.Count == 0 ? "Complete" : "Partial", values, issues,
            Contracts: local.Contracts, SiteExpenses: siteExpenses, SiteAdvances: siteAdvances, InvoiceSources: invoiceSources,
            SupplierInvoiceSources: supplierInvoiceSources, FundingPayments: fundingPayments, InventoryOperations: inventoryOperations,
            OperationalActivities: operationalActivities);
    }
}
