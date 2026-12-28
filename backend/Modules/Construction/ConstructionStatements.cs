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
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed record ConstructionStatementValue(string Kind, string Category, string? CurrencyCode, decimal Amount,
    int SourceCount, DateTimeOffset? SourceUpdatedAt, string SourceModule);
public sealed record ConstructionStatementCategoryCoverage(string Category, string Status, string SourceModule,
    string? Reason = null);
public sealed record ConstructionStatement(Guid ProjectId, Guid LegalEntityId, DateTimeOffset ReadAt, string Coverage,
    IReadOnlyList<ConstructionStatementValue> Values, IReadOnlyList<string> Issues, bool IsStale = false,
    IReadOnlyList<ConstructionContractStatement>? Contracts = null,
    IReadOnlyList<ConstructionSiteExpenseStatementSource>? SiteExpenses = null,
    IReadOnlyList<ConstructionSiteAdvanceStatementSource>? SiteAdvances = null,
    IReadOnlyList<ConstructionInvoiceStatementSource>? InvoiceSources = null,
    IReadOnlyList<ConstructionInvoiceStatementSource>? SupplierInvoiceSources = null,
    IReadOnlyList<ConstructionFundingPaymentStatementSource>? FundingPayments = null,
    IReadOnlyList<ConstructionInventoryOperationStatementSource>? InventoryOperations = null,
    IReadOnlyList<ConstructionActivityStatementSource>? OperationalActivities = null,
    IReadOnlyList<ConstructionStatementCategoryCoverage>? CategoryCoverage = null);
public sealed record ConstructionStatementScope(Guid? SiteId = null, Guid? ContractId = null, Guid? PartyId = null,
    DateOnly? FromDate = null, DateOnly? ToDate = null, string? CurrencyCode = null, string? State = null);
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
    IReadOnlyList<ConstructionPortfolioFinancialValue>? FinancialValues = null,
    IReadOnlyList<ConstructionStatementValue>? StatementValues = null, string Coverage = "Complete",
    IReadOnlyList<string>? Issues = null,
    IReadOnlyList<ConstructionStatementCategoryCoverage>? CategoryCoverage = null);
public sealed record ConstructionPortfolioPage(IReadOnlyList<ConstructionPortfolioItem> Items, int Page, int PageSize,
    bool HasMore, string Coverage, IReadOnlyList<string> Issues);

public static class ConstructionStatementsExtensions
{
    private static List<string> AllowedProjectOwnerModules(Func<string, bool> allowed)
    {
        var modules = new List<string> { "projects" };
        if (allowed("expenses.read") || allowed("expenses.audit.read")) modules.Add("expenses");
        if (allowed("inventory.cost.read")) modules.Add("inventory");
        if (allowed("purchasing.po.read")) modules.Add("purchasing");
        if (allowed("invoicing.customer_invoice.read") || allowed("invoicing.supplier_invoice.read")) modules.Add("invoicing");
        return modules;
    }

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
            Guid legalEntityId, Guid projectId, Guid? siteId, Guid? contractId, Guid? partyId,
            DateOnly? fromDate, DateOnly? toDate, string? currencyCode, string? state, bool? refresh,
            HttpContext http, ConstructionStatements statements,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if ((fromDate is not null && toDate is not null && fromDate > toDate)
                || (currencyCode is not null && (currencyCode.Trim().Length != 3 || currencyCode.Trim().Any(c => !char.IsAsciiLetter(c))))
                || (state is not null && state.Length > 40)) return Results.BadRequest();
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
                Allowed("purchasing.po.read"), Allowed("payments.read"),
                Allowed("inventory.history.read"), Allowed("inventory.cost.read"), Allowed("construction.execution.read"),
                AllowedProjectOwnerModules(Allowed), Allowed("invoicing.supplier_invoice.read"), Allowed("invoicing.customer_invoice.read"));
            var scope = new ConstructionStatementScope(siteId, contractId, partyId, fromDate, toDate,
                currencyCode?.Trim().ToUpperInvariant(), state);
            var result = await statements.ReadAsync(tenant, legalEntityId, projectId, actor, membership, permissions, scope, refresh == true, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireModuleRead("construction", "construction.statement.read");
        group.MapGet("/statement-sources", async (
            Guid legalEntityId, Guid projectId, string kind, string category, string currencyCode, int? page, int? pageSize,
            Guid? siteId, Guid? contractId, Guid? partyId, DateOnly? fromDate, DateOnly? toDate, string? state,
            HttpContext http, ConstructionStatements statements, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (kind is not ("ActualCost" or "OpenCommitment" or "ForecastEtc" or "ForecastEac" or "BillingEligible")
                || string.IsNullOrWhiteSpace(category) || category.Length > 100
                || currencyCode.Length != 3 || currencyCode.Any(c => !char.IsAsciiLetter(c))
                || (fromDate is not null && toDate is not null && fromDate > toDate)
                || (state is not null && state.Length > 40)) return Results.BadRequest();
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
            var sourceModules = new List<string>();
            var sourceIssues = new List<string>();
            if (kind is "ForecastEtc" or "ForecastEac" or "BillingEligible") sourceModules.Add("projects");
            else
            {
                sourceModules.Add("projects");
                var ownerSourcePermissions = new (string Module, string[] Permissions)[]
                {
                    ("expenses", ["expenses.read", "expenses.audit.read"]),
                    ("inventory", ["inventory.cost.read"]),
                    ("purchasing", ["purchasing.po.read"]),
                    ("invoicing", ["invoicing.supplier_invoice.read", "invoicing.customer_invoice.read"])
                };
                foreach (var owner in ownerSourcePermissions)
                {
                    var canReadOwner = owner.Module is "expenses" or "invoicing"
                        ? owner.Permissions.Any(Allowed)
                        : owner.Permissions.All(Allowed);
                    if (canReadOwner) sourceModules.Add(owner.Module);
                    else sourceIssues.Add("OwnerSourceRestricted");
                }
            }
            var reportScope = new ConstructionStatementScope(siteId, contractId, partyId, fromDate, toDate,
                currencyCode.Trim().ToUpperInvariant(), state);
            var sources = await statements.ReadProjectSourcePageAsync(tenant, legalEntityId, projectId, actor, membership,
                kind, category, currencyCode, page ?? 1, pageSize ?? 25, reportScope, sourceModules, sourceIssues, ct);
            return sources is null ? Results.NotFound() : Results.Ok(sources);
        }).RequireModuleRead("construction", "construction.statement.read");
        group.MapGet("/statement-owner-source", async (Guid legalEntityId, Guid projectId, string sourceModule,
            string sourceType, Guid sourceId, HttpContext http, ConstructionStatements statements,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
                || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership)
                || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Results.Unauthorized();
            if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var selectedEntity) && selectedEntity != legalEntityId)
                return Results.Forbid();
            var tenant=new TenantId(tenantValue);
            var subject=await subjects.LoadAsync(tenant,membership,ct);
            if(subject is null) return Results.Unauthorized();
            bool Allowed(string permission)=>authorizer.Authorize(subject,permission,PermissionScope.ForLegalEntity(tenant,new LegalEntityId(legalEntityId)))
                || authorizer.Authorize(subject,permission,PermissionScope.ForTenant(tenant));
            if(!Allowed("construction.statement.read") || !Allowed("construction.finance.read")) return Results.Forbid();
            var detail=await statements.ReadAuthorizedOwnerSourceAsync(tenant,legalEntityId,projectId,actor,membership,
                sourceModule,sourceType,sourceId,Allowed,ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireModuleRead("construction","construction.statement.read");
        group.MapGet("/portfolio", async (Guid legalEntityId, string? search, Guid? siteId, Guid? contractId, Guid? partyId,
            DateOnly? fromDate, DateOnly? toDate, string? currencyCode, string? state, int? page, int? pageSize, HttpContext http,
            ConstructionStatements statements, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if ((fromDate is not null && toDate is not null && fromDate > toDate)
                || (currencyCode is not null && (currencyCode.Trim().Length != 3 || currencyCode.Trim().Any(c => !char.IsAsciiLetter(c))))
                || (state is not null && state.Length > 40)) return Results.BadRequest();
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
            var permissions=new ConstructionStatementPermissions(Allowed("construction.finance.read"),Allowed("projects.cost.read"),
                Allowed("projects.forecast.read"),Allowed("projects.billing.read"),Allowed("subledger.statement.read"),
                Allowed("expenses.read")||Allowed("expenses.audit.read"),Allowed("purchasing.po.read"),
                Allowed("payments.read"),Allowed("inventory.history.read"),Allowed("inventory.cost.read"),Allowed("construction.execution.read"),
                AllowedProjectOwnerModules(Allowed),Allowed("invoicing.supplier_invoice.read"),Allowed("invoicing.customer_invoice.read"));
            var scope=new ConstructionStatementScope(siteId,contractId,partyId,fromDate,toDate,currencyCode?.Trim().ToUpperInvariant(),state);
            return Results.Ok(await statements.PortfolioAsync(tenant,legalEntityId,actor,membership,search,scope,permissions,
                page??1,pageSize??25,ct));
        }).RequireModuleRead("construction", "construction.statement.read");
        return app;
    }
}

public sealed record ConstructionStatementPermissions(bool Finance, bool Costs, bool Forecast, bool Billing, bool Subledger,
    bool ExpenseSources = false, bool Purchasing = false, bool Payments = false, bool InventoryHistory = false,
    bool InventoryCosts = false, bool Execution = false, IReadOnlyList<string>? OwnerSourceModules = null,
    bool SupplierInvoices = false, bool CustomerInvoices = false);

public sealed class ConstructionStatements(ITransactionCoordinator coordinator, IProjectStatementReader projects,
    ISubledgerInvoiceStatementReader subledger, IPurchasingReadCapabilities purchasing, IMemoryCache cache,
    Shared.Contracts.Expenses.IExpenseConstructionSourceReader? expenseSources = null,
    Shared.Contracts.Payments.ICompletedPaymentSourceReader? payments = null,
    Shared.Contracts.Inventory.IInventoryCapabilities? inventory = null,
    IConstructionSupplierInvoiceWorkflowCapability? supplierInvoiceWorkflow = null)
{
    public async Task<object?> ReadAuthorizedOwnerSourceAsync(TenantId tenant,Guid entity,Guid project,Guid actor,Guid membership,
        string sourceModule,string sourceType,Guid sourceId,Func<string,bool> allowed,CancellationToken ct)
    {
        if(await projects.FindAsync(tenant,entity,project,actor,membership,ct) is null) return null;
        if(sourceModule=="expenses" && sourceType.Contains("expense",StringComparison.OrdinalIgnoreCase)
            && expenseSources is not null && (allowed("expenses.read") || allowed("expenses.audit.read")))
        {
            var expense=await expenseSources.FindAsync(tenant,entity,sourceId,ct);
            return expense is null || expense.LegalEntityId!=entity || expense.ProjectId!=project ? null : new
            {
                sourceModule="expenses",sourceType,displayName=expense.MerchantName,state=expense.State,
                effectiveDate=expense.ExpenseDate,amount=expense.Amount,currencyCode=expense.CurrencyCode
            };
        }
        if(sourceModule=="inventory" && allowed("inventory.history.read") && inventory is not null)
        {
            var operation=await inventory.GetOperationSnapshotAsync(tenant.Value,entity,sourceId,ct);
            return operation is null || operation.LegalEntityId!=entity || operation.ProjectId!=project ? null : new
            {
                sourceModule="inventory",sourceType=operation.OperationType ?? sourceType,
                displayName=operation.OperationType ?? "Stock movement",state=operation.Status,
                effectiveDate=operation.OperationalDate,amount=allowed("inventory.cost.read") ? (decimal?)operation.ValuationAmount : null,
                currencyCode=allowed("inventory.cost.read") ? operation.CurrencyCode : null,quantity=operation.BaseQuantity
            };
        }
        if(sourceModule is "purchasing" or "invoicing" && sourceType.Contains("invoice",StringComparison.OrdinalIgnoreCase)
            && allowed("invoicing.supplier_invoice.read"))
        {
            var invoice=await purchasing.FindLinkedInvoiceAsync(tenant,entity,sourceId,ct);
            return invoice is null || invoice.LegalEntityId!=entity || invoice.ProjectId!=project ? null : new
            {
                sourceModule="invoicing",sourceType="SupplierInvoice",displayName=$"Supplier invoice {invoice.InvoiceSequence} · {invoice.PurchaseDescription}",
                state="Linked",currencyCode=invoice.CurrencyCode
            };
        }
        if(sourceModule=="purchasing" && allowed("purchasing.po.read"))
        {
            var order=await purchasing.FindApprovedOrderAsync(tenant,entity,sourceId,ct);
            return order is null || order.LegalEntityId!=entity || order.ProjectId!=project ? null : new
            {
                sourceModule="purchasing",sourceType="PurchaseOrder",displayName=order.Lines.Count > 0 ? order.Lines[0].Description : "Purchase order",
                state="Approved",currencyCode=order.CurrencyCode
            };
        }
        return null;
    }
    public async Task<ConstructionStatement?> ReadAsync(TenantId tenant, Guid entity, Guid project, Guid actor,
        Guid membership, ConstructionStatementPermissions permissions, bool refresh, CancellationToken ct)
        => await ReadAsync(tenant, entity, project, actor, membership, permissions, new(), refresh, ct);

    public async Task<ConstructionStatement?> ReadAsync(TenantId tenant, Guid entity, Guid project, Guid actor,
        Guid membership, ConstructionStatementPermissions permissions, ConstructionStatementScope scope, bool refresh, CancellationToken ct)
    {
        // Recheck project access even for a cached result so revoked access takes effect immediately.
        if (await projects.FindAsync(tenant, entity, project, actor, membership, ct) is null) return null;
        var key = (nameof(ConstructionStatements), tenant.Value, entity, project, actor, membership,
            permissions with { OwnerSourceModules = null }, permissions.OwnerSourceModules is null ? null : string.Join("\0", permissions.OwnerSourceModules.Order(StringComparer.Ordinal)),
            scope.SiteId, scope.ContractId, scope.PartyId, scope.FromDate, scope.ToDate, scope.CurrencyCode, scope.State);
        if (!refresh && cache.TryGetValue<ConstructionStatement>(key, out var cached) && cached is not null)
        {
            var stale = DateTimeOffset.UtcNow - cached.ReadAt > TimeSpan.FromMinutes(2);
            return stale ? cached with
            {
                IsStale = true,
                Coverage = "Stale",
                CategoryCoverage = (cached.CategoryCoverage ?? []).Select(item => item.Status is "Restricted" or "NotApplicable"
                    ? item : item with { Status = "Stale" }).ToArray()
            } : cached;
        }
        var result = await RefreshAsync(tenant, entity, project, actor, membership, permissions, scope, ct);
        if (result is not null) cache.Set(key, result, TimeSpan.FromMinutes(15));
        return result;
    }

    public async Task<ConstructionPortfolioPage> PortfolioAsync(TenantId tenant, Guid entity, Guid actor,
        Guid membership, string? search, ConstructionStatementScope scope, ConstructionStatementPermissions permissions,
        int page, int pageSize, CancellationToken ct)
    {
        var projectPage=await projects.SearchPageAsync(tenant,entity,actor,membership,search,page,pageSize,ct);
        if(projectPage.Items.Count==0) return new([],projectPage.Page,projectPage.PageSize,projectPage.HasMore,"NotApplicable",[]);
        var counts=await coordinator.ExecuteAsync(tenant,async(context,token)=>
        {
            await using var entityScope=new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)",context.Connection,context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D")); await entityScope.ExecuteNonQueryAsync(token);
            await using var command=new NpgsqlCommand("""
                with scoped_docs as (
                  select d.* from business_construction.construction_document d
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=any($3)
                    and ($4::uuid is null or d.site_id=$4)
                    and ($5::uuid is null or d.id=$5 or d.contract_id=$5)
                    and ($6::uuid is null or exists(select 1
                      from business_construction.construction_document contract_doc
                      join business_construction.contract_revision cr on cr.tenant_id=contract_doc.tenant_id
                        and cr.legal_entity_id=contract_doc.legal_entity_id and cr.document_id=contract_doc.id
                        and cr.revision=contract_doc.revision
                      where contract_doc.tenant_id=d.tenant_id and contract_doc.legal_entity_id=d.legal_entity_id
                        and contract_doc.kind='contracts' and contract_doc.id=coalesce(d.contract_id,d.id)
                        and cr.party_id=$6))
                    and ($7::date is null or d.created_at::date >= $7)
                    and ($8::date is null or d.created_at::date <= $8)
                    and ($9::text is null or d.state=$9)
                ), docs as (
                  select project_id,count(*) filter(where kind='work-packages' and state='Active')::int packages,
                    count(*) filter(where kind='certificates' and state='Certified')::int certificates,
                    count(*)::int total from scoped_docs group by project_id
                ), sites as (
                  select project_id,count(*)::int total from business_construction.construction_site
                  where tenant_id=$1 and legal_entity_id=$2 and project_id=any($3) and state<>'Cancelled'
                    and ($4::uuid is null or id=$4) group by project_id
                )
                select p.id,coalesce(s.total,0),coalesce(d.packages,0),coalesce(d.certificates,0),coalesce(d.total,0)
                from unnest($3::uuid[]) p(id) left join sites s on s.project_id=p.id left join docs d on d.project_id=p.id
                """,context.Connection,context.Transaction);
            command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(projectPage.Items.Select(item=>item.Id).ToArray());
            command.Parameters.AddWithValue(scope.SiteId is null?DBNull.Value:scope.SiteId.Value);
            command.Parameters.AddWithValue(scope.ContractId is null?DBNull.Value:scope.ContractId.Value);
            command.Parameters.AddWithValue(scope.PartyId is null?DBNull.Value:scope.PartyId.Value);
            command.Parameters.AddWithValue(scope.FromDate is null?DBNull.Value:scope.FromDate.Value);
            command.Parameters.AddWithValue(scope.ToDate is null?DBNull.Value:scope.ToDate.Value);
            command.Parameters.AddWithValue(scope.State is null?DBNull.Value:scope.State);
            var result=new Dictionary<Guid,(int Sites,int Packages,int Certificates,int Documents)>();
            await using var reader=await command.ExecuteReaderAsync(token);
            while(await reader.ReadAsync(token)) result[reader.GetGuid(0)]=(reader.GetInt32(1),reader.GetInt32(2),reader.GetInt32(3),reader.GetInt32(4));
            return result;
        },ct);
        var items=new List<ConstructionPortfolioItem>();
        foreach(var projectReference in projectPage.Items)
        {
            var statement=await ReadAsync(tenant,entity,projectReference.Id,actor,membership,permissions,scope,false,ct);
            if(statement is null) continue;
            var count=counts.GetValueOrDefault(projectReference.Id);
            var financialValues=permissions.Finance ? (statement.Contracts??[]).GroupBy(contract=>(contract.Direction,contract.CurrencyCode))
                .Select(group=>new ConstructionPortfolioFinancialValue(group.Key.Direction,group.Key.CurrencyCode,
                    group.All(contract=>contract.ContractValue is not null)?group.Sum(contract=>contract.ContractValue!.Value):null,
                    group.Sum(contract=>contract.CertifiedGross),group.Sum(contract=>contract.CertifiedNet))).ToArray() : null;
            var activities=statement.Values.Where(value=>value.Kind=="ActivityCount").Sum(value=>(int)value.Amount);
            var certified=statement.Values.Where(value=>value.Kind=="CertifiedGross").Sum(value=>value.SourceCount);
            items.Add(new(projectReference.Id,projectReference.Number,projectReference.Name,projectReference.State,count.Sites,
                count.Packages,activities,certified,permissions.Finance,financialValues,statement.Values,statement.Coverage,statement.Issues,
                statement.CategoryCoverage));
        }
        var pageIssues=items.SelectMany(item=>item.Issues??[]).Distinct(StringComparer.Ordinal).ToArray();
        var coverage=SummarizeCoverage(items.SelectMany(item=>item.CategoryCoverage??[]).ToArray());
        return new(items,projectPage.Page,projectPage.PageSize,projectPage.HasMore,coverage,pageIssues);
    }

    public async Task<ProjectStatementSourcePage?> ReadProjectSourcePageAsync(TenantId tenant, Guid entity, Guid project,
        Guid actor, Guid membership, string kind, string category, string currencyCode, int page, int pageSize,
        ConstructionStatementScope scope, IReadOnlyList<string> sourceModules, IReadOnlyList<string> sourceIssues, CancellationToken ct)
    {
        var hasOwnerScope = scope.SiteId is not null || scope.ContractId is not null || scope.PartyId is not null;
        var sourceReferences = hasOwnerScope ? await ReadOwnerSourceReferencesAsync(tenant, entity, project, scope, ct) : null;
        var sourceIds = sourceReferences?.Select(reference => reference.SourceId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (hasOwnerScope
            && (sourceIds is null || sourceIds.Length == 0))
            return new([], false, Math.Max(1, page), Math.Clamp(pageSize, 1, 100), "Partial", ["ProjectOwnerScopeUnavailable"]);
        return await projects.ReadStatementSourcesScopedAsync(tenant, entity, project, actor, membership,
            kind, category, currencyCode, page, pageSize,
            new ProjectStatementScope(scope.FromDate, scope.ToDate, scope.CurrencyCode,
                null, sourceIds, sourceModules, sourceReferences), ct) is { } result
            ? sourceIssues.Count == 0 ? result : result with
            {
                Coverage = "Partial",
                Issues = (result.Issues ?? []).Concat(sourceIssues).Distinct(StringComparer.Ordinal).ToArray()
            }
            : null;
    }

    private async Task<ConstructionStatement?> RefreshAsync(TenantId tenant, Guid entity, Guid project, Guid actor,
        Guid membership, ConstructionStatementPermissions permissions, ConstructionStatementScope scope, CancellationToken ct)
    {
        var hasOwnerScope=scope.SiteId is not null || scope.ContractId is not null || scope.PartyId is not null;
        var ownerSourceReferences = hasOwnerScope ? await ReadOwnerSourceReferencesAsync(tenant, entity, project, scope, ct) : null;
        var ownerSourceIds = ownerSourceReferences?.Select(reference => reference.SourceId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var projectScope = new ProjectStatementScope(scope.FromDate, scope.ToDate, scope.CurrencyCode,
            null, ownerSourceIds, permissions.OwnerSourceModules, ownerSourceReferences);
        var snapshot = await projects.ReadScopedAsync(tenant, entity, project, actor, membership,
            permissions.Finance && permissions.Costs, permissions.Finance && permissions.Forecast,
            permissions.Finance && permissions.Billing, projectScope, ct);
        if (snapshot is null) return null;

        var values = snapshot.Values.Select(value => new ConstructionStatementValue(value.Kind, value.Category,
            value.CurrencyCode, value.Amount, value.SourceCount, value.SourceUpdatedAt, "projects")).ToList();
        var issues = new List<string>();
        var allSiteSourceLinks = hasOwnerScope
            ? await ReadOwnerSourceAssociationsAsync(tenant, entity, project, ct)
            : [];
        var projectOwnerScopeIncomplete = snapshot.SourceReferences?.Any(reference =>
        {
            var matchingLinks = allSiteSourceLinks.Where(link => link.SourceModule == reference.SourceModule
                && link.SourceId.Equals(reference.SourceId, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matchingLinks.Length == 0) return true;
            if (scope.SiteId is { } selectedSite)
            {
                var siteLinks = matchingLinks.Where(link => link.SiteId == selectedSite).ToArray();
                if (siteLinks.Length == 0) return false;
                if (scope.ContractId is not null || scope.PartyId is not null)
                    return siteLinks.Any(link => link.ContractId is null);
                return false;
            }
            return (scope.ContractId is not null || scope.PartyId is not null)
                && matchingLinks.Any(link => link.ContractId is null);
        }) == true;
        if (projectOwnerScopeIncomplete)
        {
            issues.Add("OwnerSourceAttributionMissing");
        }
        if (hasOwnerScope) values.RemoveAll(value => value.Kind is "ForecastEtc" or "ForecastEac");
        if (scope.FromDate is not null || scope.ToDate is not null)
        {
            if (values.RemoveAll(value => value.Kind == "RemainingQuantity") > 0)
                issues.Add("CurrentBalanceDateScopeUnavailable");
        }
        IReadOnlyList<ConstructionInvoiceStatementSource> invoiceSources = [];
        IReadOnlyList<ConstructionInvoiceStatementSource> supplierInvoiceSources = [];
        if (!permissions.Finance) issues.Add("FinancialFiguresRestricted");
        if (permissions.Finance && !permissions.Costs) issues.Add("ProjectCostsRestricted");
        if (permissions.Finance && !permissions.Forecast) issues.Add("ForecastRestricted");
        else if (permissions.Finance && !hasOwnerScope && !snapshot.HasApprovedForecast) issues.Add("ForecastNotConfigured");
        if (permissions.Finance && !permissions.Billing) issues.Add("BillingRestricted");
        if (permissions.ExpenseSources && expenseSources is null) issues.Add("ExpenseSourceUnavailable");
        if (permissions.Payments && payments is null) issues.Add("PaymentSourceUnavailable");
        if (!permissions.Payments) issues.Add("PaymentSourceRestricted");
        if (permissions.InventoryHistory && inventory is null) issues.Add("InventorySourceUnavailable");
        if (permissions.Finance && permissions.Billing && !permissions.CustomerInvoices) issues.Add("CustomerInvoiceSourceRestricted");
        if (permissions.Finance && permissions.Billing && permissions.SupplierInvoices && supplierInvoiceWorkflow is null)
            issues.Add("SupplierInvoiceSourceUnavailable");
        if (permissions.Finance && permissions.Billing)
        {
            var certifiedInvoiceLinks = await ReadCertifiedInvoiceLinksAsync(tenant, entity, project, scope, ct);
            var invoiceLinkGroups = snapshot.InvoiceLinks
                .Where(_ => !hasOwnerScope)
                .Concat(certifiedInvoiceLinks)
                .GroupBy(link => (link.InvoiceId, CurrencyCode: link.CurrencyCode.Trim().ToUpperInvariant())).ToArray();
            if (invoiceLinkGroups.Any(group => group.Select(link => link.AllocatedAmount).Distinct().Count() > 1))
                issues.Add("InvoiceSourceConflict");
            var candidateInvoiceLinks = invoiceLinkGroups
                .Where(group => group.Select(link => link.AllocatedAmount).Distinct().Count() == 1)
                .Select(group => group.First() with { CurrencyCode = group.Key.CurrencyCode })
                .ToArray();
            if (!permissions.Subledger) issues.Add("SettlementRestricted");
            if (!permissions.CustomerInvoices) issues.Add("CustomerInvoiceSourceRestricted");
            if (snapshot.HasInvoiceCorrections) issues.Add("InvoiceCorrectionsNotIncluded");
            else if (!snapshot.HasCompleteInvoiceLinks) issues.Add("InvoiceLinkLimit");
            else if (hasOwnerScope && ownerSourceIds is not { Length: > 0 } && certifiedInvoiceLinks.Count == 0)
                issues.Add("InvoiceScopeUnavailable");
            else if (permissions.Subledger && permissions.CustomerInvoices && candidateInvoiceLinks.Length > 0)
            {
                var receivables = await subledger.ReadAsync(tenant, entity, candidateInvoiceLinks, ct);
                if (receivables.MatchedInvoiceCount != candidateInvoiceLinks.Length) issues.Add("ReceivableSourceIncomplete");
                var filteredReceivables = (receivables.Sources ?? []).Where(source =>
                    (scope.FromDate is null || source.InvoiceDate >= scope.FromDate)
                    && (scope.ToDate is null || source.InvoiceDate <= scope.ToDate)
                    && (scope.CurrencyCode is null || source.CurrencyCode == scope.CurrencyCode)).ToArray();
                values.AddRange(filteredReceivables.GroupBy(source => source.CurrencyCode).Select(group =>
                    new ConstructionStatementValue("OpenReceivable", "Receivable", group.Key, group.Sum(source => source.OpenAmount),
                        group.Count(), null, "subledger")));
                values.AddRange(filteredReceivables.GroupBy(source => source.CurrencyCode).Select(group =>
                    new ConstructionStatementValue("SettledReceivable", "CustomerInvoice", group.Key, group.Sum(source => source.SettledAmount),
                        group.Count(), null, "subledger")));
                invoiceSources = filteredReceivables.Select(source => new ConstructionInvoiceStatementSource(source.InvoiceId,
                    source.DisplayNumber, source.CurrencyCode, source.InvoiceDate, source.InvoicedAmount, source.SettledAmount,
                    source.OpenAmount, source.SourceCount, !permissions.Payments ? [] : (receivables.Applications ?? []).Where(application => application.InvoiceId == source.InvoiceId)
                        .Select(application => new ConstructionInvoiceApplicationStatementSource(application.PaymentId,
                            application.PaymentNumber, application.CurrencyCode, application.AppliedAmount, application.AppliedAt)).ToArray())).ToArray();
            }
            var ownerScopeSupported = scope.SiteId is null && scope.ContractId is null && scope.PartyId is null
                || ownerSourceIds is { Length: > 0 };
            if (!ownerScopeSupported) issues.Add("SupplierInvoiceScopeUnavailable");
            else if (permissions.Subledger && permissions.SupplierInvoices)
            {
                var projectSupplierInvoices = await purchasing.ListLinkedProjectInvoicesAsync(tenant, entity, project, ct);
                var scopedSupplierInvoiceIds = await ReadLinkedSupplierInvoiceIdsAsync(tenant, entity, project, scope, ct);
                var siteCashPurchaseInvoiceIds = await ReadSiteCashPurchaseInvoiceIdsAsync(tenant, entity, project, scope.SiteId, ct);
                var directPurchaseInvoiceIds = scope.ContractId is null ? siteCashPurchaseInvoiceIds : [];
                if (scope.ContractId is not null && siteCashPurchaseInvoiceIds.Length > 0 && scopedSupplierInvoiceIds.Length == 0)
                    issues.Add("SupplierInvoiceScopeUnavailable");
                var linkedSupplierInvoiceIds = projectSupplierInvoices
                    .Where(invoice => !hasOwnerScope || ownerSourceIds?.Contains(invoice.InvoiceId.ToString("D"), StringComparer.OrdinalIgnoreCase) == true)
                    .Select(invoice => invoice.InvoiceId)
                    .Concat(scopedSupplierInvoiceIds)
                    .Concat(directPurchaseInvoiceIds)
                    .Distinct()
                    .ToArray();
                if (linkedSupplierInvoiceIds.Length > 0)
                {
                    var verifiedInvoiceIds = new List<Guid>();
                    if (supplierInvoiceWorkflow is null) issues.Add("SupplierInvoiceSourceUnavailable");
                    else foreach (var invoiceId in linkedSupplierInvoiceIds)
                    {
                        var invoice = await supplierInvoiceWorkflow.GetAsync(tenant, entity, invoiceId, ct);
                        if (invoice is null || invoice.LegalEntityId != entity || invoice.Direction != "Payable"
                            || invoice.Lifecycle != "Finalized")
                        {
                            issues.Add("PayableSourceIncomplete");
                            continue;
                        }
                        if (scope.PartyId is { } partyId && invoice.PartyId != partyId) continue;
                        verifiedInvoiceIds.Add(invoiceId);
                    }
                    if (verifiedInvoiceIds.Count > 0)
                    {
                    var payables = await subledger.ReadSupplierBillsAsync(tenant, entity, verifiedInvoiceIds, ct);
                    var filteredPayables = payables.Where(item => (scope.FromDate is null || item.InvoiceDate >= scope.FromDate)
                        && (scope.ToDate is null || item.InvoiceDate <= scope.ToDate)
                        && (scope.CurrencyCode is null || item.CurrencyCode == scope.CurrencyCode)).ToArray();
                    if (filteredPayables.Length != verifiedInvoiceIds.Count) issues.Add("PayableSourceIncomplete");
                    values.AddRange(filteredPayables.GroupBy(item => item.CurrencyCode).Select(group => new ConstructionStatementValue("OpenPayable",
                        "SupplierInvoice", group.Key, group.Sum(item => item.OpenAmount), group.Count(), null, "subledger")));
                    values.AddRange(filteredPayables.GroupBy(item => item.CurrencyCode).Select(group => new ConstructionStatementValue("SettledPayable",
                        "SupplierInvoice", group.Key, group.Sum(item => item.SettledAmount), group.Count(), null, "subledger")));
                    var supplierApplications = await subledger.ReadSupplierBillApplicationsAsync(tenant, entity,
                        filteredPayables.Select(item => item.InvoiceId).ToArray(), ct);
                    supplierInvoiceSources = filteredPayables.Select(source => new ConstructionInvoiceStatementSource(source.InvoiceId,
                        source.DisplayNumber, source.CurrencyCode, source.InvoiceDate, source.InvoicedAmount, source.SettledAmount,
                        source.OpenAmount, source.SourceCount, !permissions.Payments ? [] : supplierApplications.Where(application => application.InvoiceId == source.InvoiceId)
                            .Select(application => new ConstructionInvoiceApplicationStatementSource(application.PaymentId,
                                application.PaymentNumber, application.CurrencyCode, application.AppliedAmount, application.AppliedAt)).ToArray())).ToArray();
                    }
                }
            }
        }

        var local = await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            await using (var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
            {
                entityScope.Parameters.AddWithValue(entity.ToString("D"));
                await entityScope.ExecuteNonQueryAsync(token);
            }
            await using var command = new NpgsqlCommand("""
                with docs as (
                  select * from business_construction.construction_document
                  where tenant_id=$1 and legal_entity_id=$2 and project_id=$3
                    and ($5::uuid is null or site_id=$5)
                    and ($6::uuid is null or id=$6 or contract_id=$6)
                    and ($7::uuid is null or exists(select 1 from business_construction.contract_revision cr
                      where cr.tenant_id=construction_document.tenant_id and cr.legal_entity_id=construction_document.legal_entity_id
                        and cr.document_id=coalesce(construction_document.contract_id,construction_document.id) and cr.party_id=$7 and (
                          (construction_document.kind='contracts' and cr.document_id=construction_document.id and cr.revision=construction_document.revision)
                          or (construction_document.kind='certificates' and cr.revision=(select certificate.contract_revision
                            from business_construction.certificate where tenant_id=construction_document.tenant_id
                              and legal_entity_id=construction_document.legal_entity_id and document_id=construction_document.id
                              and revision=construction_document.revision))
                          or (construction_document.kind='activities' and cr.revision=(select wp.contract_revision
                            from business_construction.activity a join business_construction.work_package wp
                              on wp.tenant_id=a.tenant_id and wp.legal_entity_id=a.legal_entity_id
                                and wp.document_id=a.work_package_id and wp.revision=(select max(wpr.revision)
                                  from business_construction.work_package wpr where wpr.tenant_id=wp.tenant_id
                                    and wpr.legal_entity_id=wp.legal_entity_id and wpr.document_id=wp.document_id)
                            where a.tenant_id=construction_document.tenant_id and a.legal_entity_id=construction_document.legal_entity_id
                              and a.document_id=construction_document.id and a.revision=construction_document.revision))
                        )))
                    and ($11::text is null or state=$11)
                ), values_by_source as (
                  select 'ActivityCount'::text kind,a.kind category,null::text currency,count(*)::numeric amount,
                    count(*)::int source_count,max(d.updated_at) updated_at
                  from docs d join business_construction.activity a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                    and a.document_id=d.id and a.revision=d.revision
                  where d.state in ('Recorded','Completed')
                    and ($8::date is null or a.occurred_on >= $8) and ($9::date is null or a.occurred_on <= $9) group by a.kind
                  union all
                  select 'ContractValue',r.direction,trim(r.currency_code),sum(l.amount),count(distinct d.id)::int,max(d.updated_at)
                  from docs d join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.id and r.revision=d.revision
                  join business_construction.contract_line l on l.tenant_id=r.tenant_id and l.legal_entity_id=r.legal_entity_id
                    and l.document_id=r.document_id and l.revision=r.revision
                  where $4 and d.state in ('Active','Completed','Terminated','Closed') and l.amount is not null
                    and ($8::date is null or r.effective_on >= $8) and ($9::date is null or r.effective_on <= $9)
                  group by r.direction,r.currency_code
                  union all
                  select 'ClaimedGross',r.direction,trim(r.currency_code),sum(c.gross_amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state in ('Draft','Issued','Disputed','Certified')
                    and ($8::date is null or c.period_end >= $8) and ($9::date is null or c.period_start <= $9)
                  group by r.direction,r.currency_code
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
                  where $4 and d.state='Certified'
                    and ($8::date is null or c.period_end >= $8) and ($9::date is null or c.period_start <= $9)
                  group by r.direction,r.currency_code
                  union all
                  select 'CertifiedNet',r.direction,trim(r.currency_code),sum(c.net_amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state='Certified'
                    and ($8::date is null or c.period_end >= $8) and ($9::date is null or c.period_start <= $9)
                  group by r.direction,r.currency_code
                  union all
                  select x.kind,r.direction,trim(r.currency_code),sum(x.amount),count(*)::int,max(d.updated_at)
                  from docs d join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                    and c.document_id=d.id and c.revision=d.revision
                  join business_construction.certificate_adjustment x on x.tenant_id=c.tenant_id and x.legal_entity_id=c.legal_entity_id
                    and x.document_id=c.document_id and x.revision=c.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=c.contract_revision
                  where $4 and d.state='Certified'
                    and ($8::date is null or c.period_end >= $8) and ($9::date is null or c.period_start <= $9)
                  group by x.kind,r.direction,r.currency_code
                  union all
                  select case when f.kind='ManagedSpend' then 'ManagedSpend' else 'AllocatedFunding' end,f.kind,trim(f.currency_code),
                    sum(a.amount),count(*)::int,max(d.updated_at)
                  from business_construction.funding_allocation a join business_construction.funding f
                    on f.tenant_id=a.tenant_id and f.legal_entity_id=a.legal_entity_id and f.document_id=a.document_id and f.revision=a.revision
                  join business_construction.construction_document d on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id
                    and d.id=f.document_id and d.revision=f.revision
                  where a.tenant_id=$1 and a.legal_entity_id=$2 and a.project_id=$3 and $4 and d.state in ('Recorded','Completed')
                    and f.kind in ('Receipt','Advance','ManagedSpend')
                    and ($5::uuid is null or d.site_id=$5) and ($6::uuid is null or d.id=$6 or d.contract_id=$6)
                    and $7::uuid is null
                    and ($8::date is null or f.occurred_on >= $8) and ($9::date is null or f.occurred_on <= $9)
                  group by f.kind,f.currency_code
                ) select kind,category,currency,amount,source_count,updated_at from values_by_source
                  where ($10::text is null or currency is null or currency=$10)
                  order by kind,category,currency
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(permissions.Finance);
            command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
            command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
            command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
            command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
            command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
            command.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode);
            command.Parameters.AddWithValue(scope.State is null ? DBNull.Value : scope.State == "Finalized" ? "Certified" : scope.State);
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
                        and ($8::date is null or x.period_end >= $8) and ($9::date is null or x.period_start <= $9)
                        and ($11::text is null or cd.state=$11)
                    ) c on true
                    where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$3 and $4 and d.kind='contracts'
                      and d.state in ('Active','Completed','Terminated','Closed')
                      and ($5::uuid is null or d.site_id=$5) and ($6::uuid is null or d.id=$6)
                      and ($7::uuid is null or r.party_id=$7)
                      and ($8::date is null or r.effective_on >= $8) and ($9::date is null or r.effective_on <= $9)
                      and ($11::text is null or d.state=$11)
                      and ($10::text is null or trim(r.currency_code)=$10) order by d.number
                    """, context.Connection, context.Transaction);
                breakdown.Parameters.AddWithValue(tenant.Value);
                breakdown.Parameters.AddWithValue(entity);
                breakdown.Parameters.AddWithValue(project);
                breakdown.Parameters.AddWithValue(permissions.Finance);
                breakdown.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
                breakdown.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
                breakdown.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
                breakdown.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
                breakdown.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
                breakdown.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode);
            breakdown.Parameters.AddWithValue(scope.State is null ? DBNull.Value : scope.State);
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
        List<ConstructionSiteAdvanceStatementSource> siteAdvances = [];
        IReadOnlyList<ConstructionFundingPaymentStatementSource> fundingPayments = [];
        IReadOnlyList<ConstructionInventoryOperationStatementSource> inventoryOperations = [];
        IReadOnlyList<ConstructionActivityStatementSource> operationalActivities = [];
        if (permissions.Finance && permissions.ExpenseSources && expenseSources is not null
            && (!hasOwnerScope || ownerSourceIds is { Length: > 0 }))
        {
            var references = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using (var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction))
                {
                    entityScope.Parameters.AddWithValue(entity.ToString("D"));
                    await entityScope.ExecuteNonQueryAsync(token);
                }
                await using var command = new NpgsqlCommand("""
                    with refs as (
                      select l.id link_id,l.site_id,s.display_name,l.source_id,l.linked_at
                      from business_construction.construction_site_owner_source_link l
                      join business_construction.construction_site s on s.tenant_id=l.tenant_id
                        and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                      where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                        and l.source_module='expenses' and l.source_type='expense'
                      union all
                      select cp.id,cp.site_id,s.display_name,cp.owner_expense_id,cp.created_at
                      from business_construction.construction_site_cash_purchase cp
                      join business_construction.construction_site s on s.tenant_id=cp.tenant_id
                        and s.legal_entity_id=cp.legal_entity_id and s.id=cp.site_id
                      where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3 and cp.owner_expense_id is not null
                    )
                    select distinct on (source_id) link_id,site_id,display_name,source_id
                    from refs where ($4::uuid is null or site_id=$4)
                      and ($5::text[] is null or source_id::text=any($5))
                    order by source_id,linked_at,link_id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value);
                command.Parameters.AddWithValue(entity);
                command.Parameters.AddWithValue(project);
                command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
                command.Parameters.AddWithValue(ownerSourceIds is null ? DBNull.Value : ownerSourceIds);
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
                if ((scope.FromDate is not null && expense.ExpenseDate < scope.FromDate)
                    || (scope.ToDate is not null && expense.ExpenseDate > scope.ToDate)
                    || (scope.CurrencyCode is not null && expense.CurrencyCode != scope.CurrencyCode)) continue;
                sourceRows.Add(new(reference.LinkId, reference.SiteId, reference.SiteName, expense.ExpenseId,
                    expense.MerchantName, expense.ExpenseDate, expense.Amount, expense.CurrencyCode, expense.State, expense.Version));
            }
            siteExpenses = sourceRows;

            var advanceReferences = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                entityScope.Parameters.AddWithValue(entity.ToString("D"));
                await entityScope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select l.id,l.site_id,s.display_name,l.source_id
                    from business_construction.construction_site_owner_source_link l
                    join business_construction.construction_site s on s.tenant_id=l.tenant_id
                      and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                    where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                      and l.source_module='expenses' and l.source_type='advance'
                      and ($4::uuid is null or l.site_id=$4)
                      and ($5::text[] is null or l.source_id::text=any($5))
                    order by l.linked_at,l.id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
                command.Parameters.AddWithValue(ownerSourceIds is null ? DBNull.Value : ownerSourceIds);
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
                if (scope.CurrencyCode is not null && advance.CurrencyCode != scope.CurrencyCode) continue;
                advanceRows.Add(new(reference.LinkId,reference.SiteId,reference.SiteName,advance.AdvanceId,advance.Purpose,
                    advance.Amount,advance.IssuedAmount,advance.AppliedAmount,advance.ReturnedAmount,advance.CurrencyCode,
                    advance.State,advance.Version,advance.IssuancePaymentId));
            }
            siteAdvances = advanceRows;
        }
        else if (permissions.Finance && permissions.ExpenseSources && expenseSources is not null && hasOwnerScope)
            issues.Add("ExpenseSourceScopeUnavailable");
        if ((scope.FromDate is not null || scope.ToDate is not null) && siteAdvances.Count > 0)
        {
            siteAdvances = [];
            issues.Add("AdvanceSourceDateUnavailable");
        }
        if (permissions.Finance && permissions.Payments && payments is not null)
        {
            var references = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                entityScope.Parameters.AddWithValue(entity.ToString("D"));
                await entityScope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select f.document_id,d.site_id,f.payment_id,f.kind,f.amount,a.amount,trim(f.currency_code)
                    from business_construction.funding f
                    join business_construction.construction_document d on d.tenant_id=f.tenant_id
                      and d.legal_entity_id=f.legal_entity_id and d.id=f.document_id and d.revision=f.revision
                    join business_construction.funding_allocation a on a.tenant_id=f.tenant_id
                      and a.legal_entity_id=f.legal_entity_id and a.document_id=f.document_id and a.revision=f.revision
                    where f.tenant_id=$1 and f.legal_entity_id=$2 and d.project_id=$3
                      and a.project_id=$3 and d.state in ('Recorded','Completed') and f.payment_id is not null
                      and ($4::uuid is null or d.site_id=$4)
                      and ($8::uuid is null or d.id=$8 or d.contract_id=$8)
                      and ($9::uuid is null or exists(select 1
                        from business_construction.construction_document contract_doc
                        join business_construction.contract_revision cr on cr.tenant_id=contract_doc.tenant_id
                          and cr.legal_entity_id=contract_doc.legal_entity_id and cr.document_id=contract_doc.id
                          and cr.revision=contract_doc.revision
                        where contract_doc.tenant_id=d.tenant_id and contract_doc.legal_entity_id=d.legal_entity_id
                          and contract_doc.kind='contracts' and contract_doc.id=coalesce(d.contract_id,d.id)
                          and cr.party_id=$9))
                      and ($5::date is null or f.occurred_on >= $5) and ($6::date is null or f.occurred_on <= $6)
                      and ($7::text is null or trim(f.currency_code)=$7)
                    order by f.occurred_on,f.document_id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
                command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
                command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
                command.Parameters.AddWithValue(scope.CurrencyCode is null ? DBNull.Value : scope.CurrencyCode);
                command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
                command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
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
            var inventoryHasOwnerScope = scope.SiteId is not null || scope.ContractId is not null || scope.PartyId is not null;
            var ownerScopeAvailable = !inventoryHasOwnerScope || ownerSourceIds is { Length: > 0 };
            if (!ownerScopeAvailable)
                issues.Add("InventorySourceScopeUnavailable");
            else
            {
                var page = await inventory.ListProjectOperationsAsync(tenant.Value, entity, project, 1, 100, ct);
                if (page.HasMore) issues.Add("InventorySourcePageIncomplete");
                var eligibleOperations = page.Items.Where(operation =>
                    (!inventoryHasOwnerScope || ownerSourceIds!.Contains(operation.OperationId.ToString("D"), StringComparer.OrdinalIgnoreCase)
                        || operation.SourceDocumentId is { } sourceDocument && ownerSourceIds.Contains(sourceDocument.ToString("D"), StringComparer.OrdinalIgnoreCase))
                    && (scope.FromDate is null || operation.OperationalDate is { } fromDate && fromDate >= scope.FromDate)
                    && (scope.ToDate is null || operation.OperationalDate is { } toDate && toDate <= scope.ToDate)
                    // Currency scopes restrict valued amounts. Unvalued inventory movements still belong in the
                    // operational statement and remain visible without a fabricated currency valuation.
                    && (scope.CurrencyCode is null || operation.CurrencyCode is null || operation.CurrencyCode == scope.CurrencyCode)
                    ).ToArray();
                if ((scope.FromDate is not null || scope.ToDate is not null)
                    && page.Items.Any(operation => operation.OperationalDate is null
                        && (!inventoryHasOwnerScope || ownerSourceIds!.Contains(operation.OperationId.ToString("D"), StringComparer.OrdinalIgnoreCase))))
                    issues.Add("InventorySourceDateUnavailable");
                inventoryOperations = eligibleOperations.Select(operation => new ConstructionInventoryOperationStatementSource(
                    operation.OperationId, operation.OperationType ?? "StockMovement", operation.OperationalDate, operation.Status,
                    operation.SourceModule, operation.SourceDocumentId, operation.BaseQuantity,
                    permissions.Finance && permissions.InventoryCosts && operation.CurrencyCode is not null ? operation.ValuationAmount : null,
                    permissions.Finance && permissions.InventoryCosts ? operation.CurrencyCode : null, operation.IsReversal)).ToArray();
            }
            if (inventoryOperations.Any(operation => operation.ValuationAmount is null) && permissions.Finance && permissions.InventoryCosts)
                issues.Add("InventoryValuationIncomplete");
        }
        if (permissions.Execution)
        {
            operationalActivities = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            {
                await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
                entityScope.Parameters.AddWithValue(entity.ToString("D"));
                await entityScope.ExecuteNonQueryAsync(token);
                await using var command = new NpgsqlCommand("""
                    select d.id,d.site_id,s.display_name,d.name,a.kind,a.occurred_on,a.quantity,a.source_reference
                    from business_construction.construction_document d
                    join business_construction.activity a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                      and a.document_id=d.id and a.revision=d.revision
                    join business_construction.construction_site s on s.tenant_id=d.tenant_id and s.legal_entity_id=d.legal_entity_id
                      and s.id=d.site_id
                    where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$3 and d.kind='activities'
                      and d.state in ('Recorded','Completed')
                      and ($4::uuid is null or d.site_id=$4) and ($5::uuid is null or d.id=$5 or d.contract_id=$5)
                      and ($6::uuid is null or exists(select 1 from business_construction.contract_revision cr
                        where cr.tenant_id=d.tenant_id and cr.legal_entity_id=d.legal_entity_id and cr.document_id=d.contract_id
                          and cr.revision=(select wp.contract_revision from business_construction.work_package wp
                            where wp.tenant_id=d.tenant_id and wp.legal_entity_id=d.legal_entity_id and wp.document_id=a.work_package_id
                              and wp.revision=(select max(wpr.revision) from business_construction.work_package wpr
                                where wpr.tenant_id=wp.tenant_id and wpr.legal_entity_id=wp.legal_entity_id and wpr.document_id=wp.document_id))
                          and cr.party_id=$6))
                      and ($7::date is null or a.occurred_on >= $7) and ($8::date is null or a.occurred_on <= $8)
                      and ($9::text is null or d.state=$9)
                    order by a.occurred_on,d.id
                    """, context.Connection, context.Transaction);
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(project);
                command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
                command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
                command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
                command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
                command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
                command.Parameters.AddWithValue(scope.State is null ? DBNull.Value : scope.State);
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
        var categoryCoverage = BuildCategoryCoverage(permissions, hasOwnerScope, snapshot, values, issues,
            siteExpenses, siteAdvances, invoiceSources, supplierInvoiceSources, fundingPayments, inventoryOperations,
            operationalActivities, local.Contracts);
        return new(project, entity, snapshot.ReadAt, SummarizeCoverage(categoryCoverage), values, issues,
            Contracts: local.Contracts, SiteExpenses: siteExpenses, SiteAdvances: siteAdvances, InvoiceSources: invoiceSources,
            SupplierInvoiceSources: supplierInvoiceSources, FundingPayments: fundingPayments, InventoryOperations: inventoryOperations,
            OperationalActivities: operationalActivities, CategoryCoverage: categoryCoverage);
    }

    private static List<ConstructionStatementCategoryCoverage> BuildCategoryCoverage(
        ConstructionStatementPermissions permissions, bool hasOwnerScope, ProjectStatementSnapshot snapshot,
        IReadOnlyList<ConstructionStatementValue> values, IReadOnlyList<string> issues,
        IReadOnlyList<ConstructionSiteExpenseStatementSource> expenses, List<ConstructionSiteAdvanceStatementSource> advances,
        IReadOnlyList<ConstructionInvoiceStatementSource> customerInvoices, IReadOnlyList<ConstructionInvoiceStatementSource> supplierInvoices,
        IReadOnlyList<ConstructionFundingPaymentStatementSource> fundingPayments,
        IReadOnlyList<ConstructionInventoryOperationStatementSource> inventoryOperations,
        IReadOnlyList<ConstructionActivityStatementSource> activities, List<ConstructionContractStatement> contracts)
    {
        static bool HasIssue(IReadOnlyList<string> all, params string[] codes) => codes.Any(all.Contains);
        static ConstructionStatementCategoryCoverage Item(string category, string module, string status, string? issue = null) =>
            new(category, status, module, issue);
        var restrictedFinancial = !permissions.Finance;
        var projectCoverageIssue = issues.FirstOrDefault(issue => issue is "ProjectOwnerScopeUnavailable" or "SiteOwnerSourceCoveragePartial"
            or "OwnerSourceAttributionMissing");
        var invoiceIssue = issues.FirstOrDefault(issue => issue is "InvoiceLinkLimit" or "InvoiceScopeUnavailable"
            or "InvoiceCorrectionsNotIncluded" or "InvoiceSourceConflict" or "ReceivableSourceIncomplete");
        var supplierIssue = issues.FirstOrDefault(issue => issue is "SupplierInvoiceScopeUnavailable" or "PayableSourceIncomplete"
            or "SupplierInvoiceSourceRestricted" or "SupplierInvoiceSourceUnavailable");
        var coverage = new List<ConstructionStatementCategoryCoverage>
        {
            Item("projectCosts", "projects", restrictedFinancial || !permissions.Costs ? "Restricted"
                : projectCoverageIssue is not null ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.Costs ? "ProjectCostsRestricted" : projectCoverageIssue),
            Item("commitments", "projects", restrictedFinancial || !permissions.Costs ? "Restricted"
                : projectCoverageIssue is not null ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.Costs ? "ProjectCostsRestricted" : projectCoverageIssue),
            Item("forecast", "projects", restrictedFinancial || !permissions.Forecast ? "Restricted"
                : hasOwnerScope ? "NotApplicable"
                : !snapshot.HasApprovedForecast ? "Complete"
                : issues.Contains("ForecastCommitmentConflict") ? "Partial" : "Complete",
                restrictedFinancial || !permissions.Forecast ? "ForecastRestricted"
                    : hasOwnerScope ? "ForecastProjectScoped"
                    : !snapshot.HasApprovedForecast ? "ForecastNotConfigured"
                    : issues.Contains("ForecastCommitmentConflict") ? "ForecastCommitmentConflict" : null),
            Item("customerInvoices", "subledger", restrictedFinancial || !permissions.Billing || !permissions.Subledger || !permissions.CustomerInvoices ? "Restricted"
                : invoiceIssue is not null ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.Billing ? "BillingRestricted" : !permissions.Subledger ? "SettlementRestricted"
                    : !permissions.CustomerInvoices ? "CustomerInvoiceSourceRestricted" : invoiceIssue),
            Item("supplierInvoices", "subledger", restrictedFinancial || !permissions.Billing || !permissions.Subledger || !permissions.SupplierInvoices ? "Restricted"
                : supplierIssue == "SupplierInvoiceSourceUnavailable" ? "Unavailable"
                : supplierIssue is not null ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.Billing ? "BillingRestricted"
                    : !permissions.Subledger ? "SettlementRestricted"
                    : !permissions.SupplierInvoices ? "SupplierInvoiceSourceRestricted" : supplierIssue),
            Item("payments", "subledger", restrictedFinancial || !permissions.Subledger || !permissions.Payments ? "Restricted"
                : HasIssue(issues, "PaymentSourceUnavailable") ? "Unavailable"
                : HasIssue(issues, "ReceivableSourceIncomplete", "PayableSourceIncomplete", "FundingPaymentSourceIncomplete") ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.Subledger ? "SettlementRestricted" : !permissions.Payments ? "PaymentSourceRestricted"
                    : issues.FirstOrDefault(issue => issue is "ReceivableSourceIncomplete" or "PayableSourceIncomplete" or "FundingPaymentSourceIncomplete")),
            Item("expenses", "expenses", restrictedFinancial || !permissions.ExpenseSources ? "Restricted"
                : HasIssue(issues, "ExpenseSourceUnavailable") ? "Unavailable"
                : HasIssue(issues, "ExpenseSourceIncomplete", "ExpenseSourceScopeUnavailable", "AdvanceSourceIncomplete", "AdvanceSourceScopeUnavailable") ? "Partial"
                : "Complete",
                restrictedFinancial || !permissions.ExpenseSources ? "OwnerSourceRestricted"
                    : issues.FirstOrDefault(issue => issue is "ExpenseSourceUnavailable" or "ExpenseSourceIncomplete" or "ExpenseSourceScopeUnavailable" or "AdvanceSourceIncomplete" or "AdvanceSourceScopeUnavailable")),
            Item("inventory", "inventory", !permissions.InventoryHistory ? "Restricted"
                : HasIssue(issues, "InventorySourceUnavailable") ? "Unavailable"
                : HasIssue(issues, "InventorySourceScopeUnavailable", "InventorySourceDateUnavailable", "InventorySourcePageIncomplete", "InventoryValuationIncomplete") ? "Partial"
                : "Complete",
                !permissions.InventoryHistory ? "OwnerSourceRestricted"
                : issues.FirstOrDefault(issue => issue is "InventorySourceUnavailable" or "InventorySourceScopeUnavailable" or "InventorySourceDateUnavailable" or "InventorySourcePageIncomplete" or "InventoryValuationIncomplete")),
            Item("commercial", "construction", restrictedFinancial ? "Restricted"
                : HasIssue(issues, "PolicyEffectsNotIncluded", "ContractValueIncomplete") ? "Partial"
                : contracts.Count > 0 || values.Any(value => value.SourceModule == "construction") ? "Complete" : "NotApplicable",
                restrictedFinancial ? "FinancialFiguresRestricted" : issues.FirstOrDefault(issue => issue is "PolicyEffectsNotIncluded" or "ContractValueIncomplete")),
            Item("activities", "construction", !permissions.Execution ? "Restricted"
                : "Complete",
                !permissions.Execution ? "OwnerSourceRestricted" : null)
        };
        return coverage;
    }

    private static string SummarizeCoverage(IReadOnlyList<ConstructionStatementCategoryCoverage> coverage)
    {
        if (coverage.Count > 0 && coverage.All(item => item.Status is "Restricted" or "NotApplicable")) return "Restricted";
        if (coverage.Any(item => item.Status == "Unavailable")) return "Unavailable";
        if (coverage.Any(item => item.Status == "Stale")) return "Stale";
        if (coverage.Any(item => item.Status == "Restricted")) return "Restricted";
        if (coverage.Any(item => item.Status == "Partial")) return "Partial";
        return "Complete";
    }

    private Task<IReadOnlyList<ProjectInvoiceStatementLink>> ReadCertifiedInvoiceLinksAsync(TenantId tenant, Guid entity,
        Guid project, ConstructionStatementScope scope, CancellationToken ct) =>
        coordinator.ExecuteAsync<IReadOnlyList<ProjectInvoiceStatementLink>>(tenant, async (context, token) =>
        {
            await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D"));
            await entityScope.ExecuteNonQueryAsync(token);
            await using var command = new NpgsqlCommand("""
                select h.owner_id,trim(r.currency_code),sum(h.amount)
                from business_construction.construction_document d
                join business_construction.certificate c on c.tenant_id=d.tenant_id and c.legal_entity_id=d.legal_entity_id
                  and c.document_id=d.id and c.revision=d.revision
                join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                  and r.document_id=d.contract_id and r.revision=c.contract_revision
                join business_construction.owner_handoff h on h.tenant_id=d.tenant_id and h.legal_entity_id=d.legal_entity_id
                  and h.document_id=d.id and h.state='Completed' and h.owner_id is not null
                where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$3 and d.kind='certificates'
                  and d.state in ('Certified','Completed') and r.direction='Customer'
                  and ($4::uuid is null or d.site_id=$4) and ($5::uuid is null or d.contract_id=$5)
                  and ($6::uuid is null or r.party_id=$6)
                  and ($7::date is null or c.period_end >= $7) and ($8::date is null or c.period_start <= $8)
                  and ($9::text is null or d.state=$9)
                group by h.owner_id,trim(r.currency_code)
                order by h.owner_id,trim(r.currency_code)
                limit 501
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
            command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
            command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
            command.Parameters.AddWithValue(scope.FromDate is null ? DBNull.Value : scope.FromDate.Value);
            command.Parameters.AddWithValue(scope.ToDate is null ? DBNull.Value : scope.ToDate.Value);
            command.Parameters.AddWithValue(scope.State is null ? DBNull.Value : scope.State);
            var result = new List<ProjectInvoiceStatementLink>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetDecimal(2)));
            return result;
        }, ct);

    private Task<Guid[]> ReadLinkedSupplierInvoiceIdsAsync(TenantId tenant, Guid entity, Guid project,
        ConstructionStatementScope scope, CancellationToken ct) =>
        coordinator.ExecuteAsync<Guid[]>(tenant, async (context, token) =>
        {
            await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D"));
            await entityScope.ExecuteNonQueryAsync(token);
            await using var command = new NpgsqlCommand("""
                select distinct l.source_id
                from business_construction.construction_site_owner_source_link l
                where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                  and l.source_module='purchasing' and l.source_type='supplier-invoice'
                  and ($4::uuid is null or l.site_id=$4) and ($5::uuid is null or l.contract_id=$5)
                  and ($6::uuid is null or exists(
                    select 1 from business_construction.construction_document d
                    join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                      and r.document_id=d.id and r.revision=d.revision
                    where d.tenant_id=l.tenant_id and d.legal_entity_id=l.legal_entity_id
                      and d.kind='contracts' and d.id=l.contract_id and r.party_id=$6))
                order by l.source_id
                limit 501
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
            command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
            command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
            var result = new List<Guid>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) result.Add(reader.GetGuid(0));
            return result.ToArray();
        }, ct);

    private Task<Guid[]> ReadSiteCashPurchaseInvoiceIdsAsync(TenantId tenant, Guid entity, Guid project,
        Guid? siteId, CancellationToken ct) =>
        coordinator.ExecuteAsync<Guid[]>(tenant, async (context, token) =>
        {
            await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D"));
            await entityScope.ExecuteNonQueryAsync(token);
            await using var command = new NpgsqlCommand("""
                select distinct supplier_invoice_id
                from business_construction.construction_site_cash_purchase
                where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and supplier_invoice_id is not null
                  and invoice_state='Finalized' and ($4::uuid is null or site_id=$4)
                order by supplier_invoice_id
                limit 501
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(siteId is null ? DBNull.Value : siteId.Value);
            var result = new List<Guid>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) result.Add(reader.GetGuid(0));
            return result.ToArray();
        }, ct);

    private Task<Shared.Contracts.Projects.ProjectStatementSourceReference[]?> ReadOwnerSourceReferencesAsync(TenantId tenant, Guid entity, Guid project,
        ConstructionStatementScope scope, CancellationToken ct) =>
        coordinator.ExecuteAsync<Shared.Contracts.Projects.ProjectStatementSourceReference[]?>(tenant, async (context, token) =>
        {
            await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D"));
            await entityScope.ExecuteNonQueryAsync(token);
            await using var command = new NpgsqlCommand("""
                with refs as (
                  select l.source_module,l.source_id::text source_id,l.site_id,l.contract_id
                  from business_construction.construction_site_owner_source_link l
                  join business_construction.construction_site s on s.tenant_id=l.tenant_id
                    and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                  where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                    and ($4::uuid is null or l.site_id=$4)
                    and ($5::uuid is null or l.contract_id=$5)
                    and ($6::uuid is null or exists(
                      select 1 from business_construction.construction_document contract_doc
                      join business_construction.contract_revision cr on cr.tenant_id=contract_doc.tenant_id
                        and cr.legal_entity_id=contract_doc.legal_entity_id and cr.document_id=contract_doc.id
                        and cr.revision=contract_doc.revision
                      where contract_doc.tenant_id=l.tenant_id and contract_doc.legal_entity_id=l.legal_entity_id
                        and contract_doc.kind='contracts' and contract_doc.id=l.contract_id and cr.party_id=$6))
                  union all
                  select 'invoicing',cp.supplier_invoice_id::text,cp.site_id,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3
                    and cp.supplier_invoice_id is not null and cp.invoice_state='Finalized'
                    and ($4::uuid is null or cp.site_id=$4) and $5::uuid is null and $6::uuid is null
                  union all
                  select 'inventory',receipt.operation_id::text,cp.site_id,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  cross join lateral unnest(cp.receipt_ids) receipt(operation_id)
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3
                    and ($4::uuid is null or cp.site_id=$4) and $5::uuid is null and $6::uuid is null
                  union all
                  select 'expenses',cp.owner_expense_id::text,cp.site_id,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3 and cp.owner_expense_id is not null
                    and ($4::uuid is null or cp.site_id=$4) and $5::uuid is null and $6::uuid is null
                )
                select distinct source_module,source_id from refs
                order by source_module,source_id
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            command.Parameters.AddWithValue(scope.SiteId is null ? DBNull.Value : scope.SiteId.Value);
            command.Parameters.AddWithValue(scope.ContractId is null ? DBNull.Value : scope.ContractId.Value);
            command.Parameters.AddWithValue(scope.PartyId is null ? DBNull.Value : scope.PartyId.Value);
            var values = new List<Shared.Contracts.Projects.ProjectStatementSourceReference>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) values.Add(new(reader.GetString(0), reader.GetString(1)));
            return values.ToArray();
        }, ct);

    private Task<OwnerSourceAssociation[]> ReadOwnerSourceAssociationsAsync(TenantId tenant, Guid entity, Guid project,
        CancellationToken ct) => coordinator.ExecuteAsync<OwnerSourceAssociation[]>(tenant, async (context, token) =>
        {
            await using var entityScope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)", context.Connection, context.Transaction);
            entityScope.Parameters.AddWithValue(entity.ToString("D"));
            await entityScope.ExecuteNonQueryAsync(token);
            await using var command = new NpgsqlCommand("""
                with refs as (
                  select l.source_module,l.source_id::text source_id,l.site_id,l.contract_id,cr.party_id
                  from business_construction.construction_site_owner_source_link l
                  join business_construction.construction_site s on s.tenant_id=l.tenant_id
                    and s.legal_entity_id=l.legal_entity_id and s.id=l.site_id
                  left join business_construction.construction_document d on d.tenant_id=l.tenant_id
                    and d.legal_entity_id=l.legal_entity_id and d.id=l.contract_id and d.kind='contracts'
                  left join business_construction.contract_revision cr on cr.tenant_id=d.tenant_id
                    and cr.legal_entity_id=d.legal_entity_id and cr.document_id=d.id and cr.revision=d.revision
                  where l.tenant_id=$1 and l.legal_entity_id=$2 and l.project_id=$3
                  union all
                  select 'invoicing',cp.supplier_invoice_id::text,cp.site_id,null::uuid,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3
                    and cp.supplier_invoice_id is not null and cp.invoice_state='Finalized'
                  union all
                  select 'inventory',receipt.operation_id::text,cp.site_id,null::uuid,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  cross join lateral unnest(cp.receipt_ids) receipt(operation_id)
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3
                  union all
                  select 'expenses',cp.owner_expense_id::text,cp.site_id,null::uuid,null::uuid
                  from business_construction.construction_site_cash_purchase cp
                  where cp.tenant_id=$1 and cp.legal_entity_id=$2 and cp.project_id=$3 and cp.owner_expense_id is not null
                )
                select distinct source_module,source_id,site_id,contract_id,party_id from refs
                order by source_module,source_id,site_id,contract_id,party_id
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(project);
            var values = new List<OwnerSourceAssociation>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) values.Add(new(reader.GetString(0), reader.GetString(1), reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetGuid(4)));
            return values.ToArray();
        }, ct);

    private sealed record OwnerSourceAssociation(string SourceModule, string SourceId, Guid SiteId, Guid? ContractId, Guid? PartyId);
}
