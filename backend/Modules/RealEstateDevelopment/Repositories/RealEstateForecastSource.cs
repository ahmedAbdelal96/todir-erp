using System.Text.Json;
using Core.Services;
using Shared.Contracts.Banking;
using Shared.Contracts.Planning;
using Shared.Primitives.Identifiers;
using Modules.RealEstateDevelopment.Services;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class RealEstateForecastSource(IPlatformAdminSurfaceStore platform, RealEstateDevelopmentService contracts,
    CollectionService collections, DevelopmentCostRepository costs) : IOwnerCashForecastSource, IPlanningOwnerReconciliationSource
{
    public string SourceModule => "real-estate-development";

    public async Task<IReadOnlyList<OwnerCashForecastLine>> ReadAsync(TenantId tenant, Guid legalEntityId,
        DateOnly asOfDate, DateOnly horizonEndDate, CancellationToken ct)
    {
        if (horizonEndDate < asOfDate) return [];
        var facts = new List<OwnerCashForecastLine>();
        var seen = new HashSet<Guid>();
        for (var page = 1; ; page++)
        {
            var contractsPage = await contracts.ListSaleContractsAsync(tenant,legalEntityId,null,null,null,null,null,page,100,ct);
            foreach (var sale in contractsPage.Items)
            {
                if (sale.State != "Recorded" || !seen.Add(sale.Id)) continue;
                for (var segment = 1; ; segment++)
                {
                    var statement = await collections.StatementAsync(tenant,legalEntityId,sale.Id,null,asOfDate,segment,100,
                        null,null,null,null,null,null,ct);
                    foreach (var row in statement.Items)
                    {
                        if (row.Source is not { Outstanding: > 0 } owner || row.DueDate is not DateOnly due ||
                            due < asOfDate || due > horizonEndDate || row.Coverage != "Verified") continue;
                        facts.Add(new(SourceModule,sale.Id.ToString("D"),owner.Obligation.OpenItemId.ToString("D"),
                            owner.OwnerVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),legalEntityId,
                            due,"Inflow",owner.Outstanding,row.Currency,"IssuedReceivable","Verified"));
                    }
                    if (!statement.HasMore) break;
                }
            }
            if (!contractsPage.HasMore) break;
        }
        // Assigned rights are restrictions, never a second receipt or independent cash outflow.
        var restricted = (await costs.ListAssignedRightsAsync(tenant,legalEntityId,null,null,ct))
            .Where(r => r.State == "Active" && r.EffectiveFrom <= horizonEndDate &&
                        (!r.EffectiveTo.HasValue || r.EffectiveTo.Value >= asOfDate))
            .Select(r => r.ContractId).ToHashSet();
        return facts.Select(f => restricted.Contains(Guid.Parse(f.SourceDocumentId))
            ? f with { Coverage = "AssignedRightRestricted" } : f).ToArray();
    }

    public async Task<IReadOnlyList<PlanningOwnerFinancialFact>> ListFinancialFactsAsync(TenantId tenantId,
        Guid? legalEntityId, CancellationToken cancellationToken = default)
    {
        Guid[] entities = legalEntityId.HasValue ? [legalEntityId.Value] :
            (await platform.LoadTenantContextAsync(tenantId,cancellationToken))?.LegalEntities
                .Select(e=>e.Id).ToArray() ?? [];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var facts = new List<PlanningOwnerFinancialFact>();
        foreach (var entity in entities)
            foreach (var line in await ReadAsync(tenantId,entity,today,today.AddYears(1),cancellationToken))
                facts.Add(new(SourceModule,line.SourceDocumentId,line.SourceLineId,line.SourceVersion,entity,
                    new(line.DueDate.Year,line.DueDate.Month,1),"EXPECTED_COLLECTION",
                    JsonSerializer.Serialize(new { contractId = line.SourceDocumentId,coverage = line.Coverage }),
                    "Expected",line.Amount,line.CurrencyCode,line.SourceLineId,"Cash"));
        return facts;
    }
}
