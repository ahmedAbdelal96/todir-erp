using System.Globalization;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shared.Contracts.Catalog;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed record ConstructionImportRequest(string Kind,string Text,IReadOnlyDictionary<string,string> Columns,Guid? ProjectId,Guid? ContractId);
public sealed record ConstructionImportRow(int RowNumber,IReadOnlyDictionary<string,object?> Values,IReadOnlyList<string> Errors);
public sealed record ConstructionImportPreview(IReadOnlyList<string> Headers,IReadOnlyList<ConstructionImportRow> Rows);

public static class ConstructionImports
{
    private static readonly HashSet<string> BoqFields = new(StringComparer.Ordinal) {
        "description","basis","section","unitCode","quantity","materialRate","laborRate","equipmentRate",
        "subcontractRate","overheadRate","sellingRate","fixedAmount","marginPercent","markupPercent" };
    private static readonly HashSet<string> OpeningFields = new(StringComparer.Ordinal) {
        "rowKey","kind","contractLine","quantity","amount","currencyCode","reference" };
    private static readonly HashSet<string> Numeric = new(StringComparer.Ordinal) {
        "quantity","materialRate","laborRate","equipmentRate","subcontractRate","overheadRate","sellingRate","fixedAmount","marginPercent","markupPercent","amount" };
    private static readonly string[] PriceFields=["sellingRate","fixedAmount","marginPercent","markupPercent"];

    public static WebApplication MapConstructionImports(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}/imports")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapPost("/preview",async(Guid legalEntityId,ConstructionImportRequest request,HttpContext http,ConstructionStore store,
            IProjectStatementReader projects,ICatalogUnitReader units,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            if(request.Kind is not ("boq" or "opening")) return Results.BadRequest();
            var permission=request.Kind=="boq"?"construction.commercial.manage":"construction.opening.manage";
            var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission,legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.finance.manage",legalEntityId,ct))?.Allowed!=true) return Results.Forbid();
            if(request.ProjectId is {} project && await projects.FindAsync(access.Tenant,legalEntityId,project,access.ActorId,access.MembershipId,ct) is null) return Results.Forbid();
            if(request.Kind=="opening" && request.ProjectId is null) return Results.BadRequest();
            try
            {
                ContractDetails? contract=null;
                if(request.Kind=="opening" && request.ContractId is {} id)
                {
                    var doc=await store.GetAsync(access.Tenant,legalEntityId,"contracts",id,ct);
                    if(doc is null || doc.ProjectId!=request.ProjectId) return Results.BadRequest();
                    contract=ConstructionJson.Read<ContractDetails>(doc.Details);
                }
                return Results.Ok(await PreviewAsync(request,access.Tenant,units,contract,ct));
            }
            catch(ConstructionException e)
            {
                return Results.Problem(statusCode:400,title:e.Code,extensions:new Dictionary<string,object?> {["code"]=e.Code});
            }
        });
        return app;
    }

    private static async Task<ConstructionImportPreview> PreviewAsync(ConstructionImportRequest request,TenantId tenant,ICatalogUnitReader units,
        ContractDetails? contract,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Text) || request.Text.Length>1_000_000 || request.Columns is null)
            throw new ConstructionException("construction.import_invalid");
        var allowed=request.Kind=="boq"?BoqFields:OpeningFields;
        if(request.Columns.Keys.Any(k=>!allowed.Contains(k))) throw new ConstructionException("construction.import_mapping_invalid");
        var parsed=Parse(request.Text);
        if(parsed.Count<2 || parsed.Count>501) throw new ConstructionException("construction.import_row_limit");
        var headers=parsed[0].Select(s=>s.Trim().TrimStart('\uFEFF')).ToArray();
        if(headers.Any(string.IsNullOrWhiteSpace) || headers.Distinct(StringComparer.Ordinal).Count()!=headers.Length ||
           request.Columns.Values.Any(h=>!headers.Contains(h,StringComparer.Ordinal))) throw new ConstructionException("construction.import_header_invalid");
        var indexes=request.Columns.ToDictionary(x=>x.Key,x=>Array.IndexOf(headers,x.Value),StringComparer.Ordinal);
        var rows=new List<ConstructionImportRow>(); var rowKeys=new HashSet<string>(StringComparer.Ordinal);
        var unitCache=new Dictionary<string,Guid?>(StringComparer.OrdinalIgnoreCase);
        for(var i=1;i<parsed.Count;i++)
        {
            var cells=parsed[i]; var values=new Dictionary<string,object?>(StringComparer.Ordinal); var errors=new List<string>();
            if(cells.Count!=headers.Length) errors.Add("column_count");
            foreach(var (field,index) in indexes)
            {
                var text=index<cells.Count?cells[index].Trim():"";
                if(text.Length==0) continue;
                if(text.Length>2000 || text[0] is '=' or '+' or '-' or '@' || text.Contains("#REF!",StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("]!",StringComparison.Ordinal) || text.Contains("://",StringComparison.Ordinal))
                { errors.Add(field+"_unsafe"); continue; }
                if(Numeric.Contains(field))
                {
                    if(!decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number) ||
                        number<0 || number>1_000_000_000_000m || decimal.Round(number,8)!=number) errors.Add(field+"_invalid");
                    else values[field]=number.ToString(CultureInfo.InvariantCulture);
                }
                else values[field]=text;
            }
            if(request.Kind=="boq")
            {
                if(!values.ContainsKey("description")) errors.Add("description_required");
                var basis=values.GetValueOrDefault("basis") as string;
                if(basis is not ("UnitRate" or "Fixed" or "TimeRate")) errors.Add("basis_invalid");
                if(basis!="Fixed" && !values.ContainsKey("quantity")) errors.Add("quantity_required");
                if(values.GetValueOrDefault("unitCode") is string code)
                {
                    if(!unitCache.TryGetValue(code,out var unit))
                    {
                        var result=await units.SearchActiveUnitsAsync(tenant,code,1,100,ct);
                        var matches=result.Items.Where(u=>string.Equals(u.Code,code,StringComparison.OrdinalIgnoreCase)).ToArray();
                        unit=matches.Length==1?matches[0].UnitId:null;
                        unitCache[code]=unit;
                    }
                    if(unit is null) errors.Add("unit_not_found");
                    else values["unitId"]=unit;
                    values.Remove("unitCode");
                }
                else if(basis!="Fixed") errors.Add("unit_required");
                var prices=PriceFields.Count(values.ContainsKey);
                if(prices!=1) errors.Add("price_required");
            }
            else
            {
                var key=values.GetValueOrDefault("rowKey") as string;
                if(string.IsNullOrWhiteSpace(key) || !rowKeys.Add(key)) errors.Add("row_key_duplicate_or_missing");
                var kind=values.GetValueOrDefault("kind") as string;
                if(kind is not ("ContractLine" or "CertifiedQuantity" or "CertifiedValue" or "ManagedSpend" or "Receivable" or "Payable")) errors.Add("kind_invalid");
                if(kind!="ManagedSpend")
                {
                    var line=values.GetValueOrDefault("contractLine") as string;
                    var matches=contract?.Lines.Where(l=>l.Id?.ToString("D")==line || string.Equals(l.Description,line,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
                    if(matches.Length!=1) errors.Add("contract_line_invalid");
                    else values["contractLineId"]=matches[0].Id;
                    values.Remove("contractLine");
                }
                if(kind=="CertifiedQuantity" && !values.ContainsKey("quantity")) errors.Add("quantity_required");
                if(kind is "CertifiedValue" or "ManagedSpend" or "Receivable" or "Payable" && !values.ContainsKey("amount")) errors.Add("amount_required");
                if(kind is "ManagedSpend" or "Receivable" or "Payable" && !values.ContainsKey("reference")) errors.Add("reference_required");
            }
            rows.Add(new(i+1,values,errors));
        }
        return new(headers,rows);
    }

    private static List<List<string>> Parse(string text)
    {
        var first=text.Split('\n',2)[0];
        var delimiter=first.Contains('\t',StringComparison.Ordinal)?'\t':first.Contains(';',StringComparison.Ordinal)?';':',';
        var rows=new List<List<string>>(); var row=new List<string>(); var cell=new System.Text.StringBuilder(); var quoted=false;
        for(var i=0;i<text.Length;i++)
        {
            var ch=text[i];
            if(ch=='"')
            {
                if(quoted && i+1<text.Length && text[i+1]=='"') { cell.Append('"'); i++; }
                else if(quoted || cell.Length==0) quoted=!quoted;
                else throw new ConstructionException("construction.import_csv_invalid");
            }
            else if(!quoted && ch==delimiter) { row.Add(cell.ToString()); cell.Clear(); }
            else if(!quoted && ch is '\r' or '\n')
            {
                if(ch=='\r' && i+1<text.Length && text[i+1]=='\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if(row.Any(s=>s.Length>0)) rows.Add(row);
                row=[];
            }
            else cell.Append(ch);
            if(rows.Count>501 || row.Count>100) throw new ConstructionException("construction.import_row_limit");
        }
        if(quoted) throw new ConstructionException("construction.import_csv_invalid");
        if(cell.Length>0 || row.Count>0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }
}
