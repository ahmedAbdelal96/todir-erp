using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class DevelopmentCostService(
    DevelopmentCostRepository repo,
    RealEstateDevelopmentService contracts,
    CollectionService collections,
    IProjectStatementReader projects,
    IDirectoryCapabilities directory,
    IFinanceBaseCapabilities financeBase,
    IModuleLifecycleEnforcer lifecycle,
    TimeProvider clock)
{
    private static readonly HashSet<string> AllowedScopeKinds = new(StringComparer.Ordinal)
    {
        "Development", "Location", "Unit"
    };

    private static readonly HashSet<string> AllowedAllocationMethods = new(StringComparer.Ordinal)
    {
        "Direct", "MeasuredArea", "PlannedArea", "EqualCount", "RelativeValue"
    };

    public async Task<IReadOnlyList<DevelopmentCostPoolDto>> ListPoolsAsync(TenantId tenant, Guid entity, Guid? developmentId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListPoolsAsync(tenant, entity, developmentId, ct);
    }

    public async Task<DevelopmentCostPoolDto> CreatePoolAsync(TenantId tenant, Guid entity, Guid actor, CreateCostPoolRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        await contracts.GetDevelopmentAsync(tenant, entity, input.DevelopmentId, ct);

        if (!AllowedScopeKinds.Contains(input.ScopeKind))
            throw new RealEstateDevelopmentException("realestate.cost_scope_invalid");
        if (!AllowedAllocationMethods.Contains(input.AllocationMethod))
            throw new RealEstateDevelopmentException("realestate.allocation_method_invalid");

        if (input.ScopeKind == "Location" && !input.LocationId.HasValue)
            throw new RealEstateDevelopmentException("realestate.location_required");
        if (input.ScopeKind == "Unit" && !input.PropertyUnitId.HasValue)
            throw new RealEstateDevelopmentException("realestate.unit_required");

        var code = RealEstateCommercialRules.NormalizeReference(input.PoolCode, 64, "realestate.pool_code_required");
        var name = RealEstateCommercialRules.NormalizeReference(input.DisplayName, 160, "realestate.pool_name_required");
        var currency = NormalizeCurrency(input.CurrencyCode);
        var policy = RealEstateCommercialRules.NormalizeReference(input.PolicyReference, 200, "realestate.policy_reference_required");

        return await repo.CreatePoolAsync(tenant, entity, actor, input with
        {
            PoolCode = code,
            DisplayName = name,
            CurrencyCode = currency,
            PolicyReference = policy
        }, ct);
    }

    public async Task<IReadOnlyList<CostSourceAttributionDto>> ListAttributionsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? poolId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListAttributionsAsync(tenant, entity, developmentId, poolId, ct);
    }

    public async Task<CostSourceAttributionDto> AttributeProjectCostAsync(
        TenantId tenant,
        Guid entity,
        Guid actor,
        Guid membershipId,
        string idempotencyKey,
        AttributeProjectCostRequest input,
        CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");

        if (!AllowedScopeKinds.Contains(input.TargetScopeKind))
            throw new RealEstateDevelopmentException("realestate.cost_scope_invalid");
        if (input.AttributedAmount < 0m || (!input.CorrectionOfId.HasValue && input.AttributedAmount <= 0m))
            throw new RealEstateDevelopmentException("realestate.cost_amount_invalid");

        var dev = await contracts.GetDevelopmentAsync(tenant, entity, input.DevelopmentId, ct);
        if (dev.ProjectId != input.ProjectId)
            throw new RealEstateDevelopmentException("realestate.project_mismatch", 409);

        var sourceFact = await FindProjectSourceFactAsync(tenant, entity, input.ProjectId, actor, membershipId, input.SourceFactId, ct)
            ?? throw new RealEstateDevelopmentException("realestate.project_source_fact_not_found", 404);

        if (input.PoolId.HasValue)
        {
            var pool = await repo.GetPoolAsync(tenant, entity, input.PoolId.Value, ct)
                ?? throw new RealEstateDevelopmentException("realestate.cost_pool_not_found", 404);
            if (pool.DevelopmentId != input.DevelopmentId)
                throw new RealEstateDevelopmentException("realestate.cost_pool_development_mismatch", 409);
            if (!string.Equals(pool.CurrencyCode, sourceFact.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                throw new RealEstateDevelopmentException("realestate.currency_mismatch", 409);
        }

        if (input.TargetScopeKind == "Location" && !input.TargetLocationId.HasValue)
            throw new RealEstateDevelopmentException("realestate.location_required");
        if (input.TargetScopeKind == "Unit" && !input.TargetUnitId.HasValue)
            throw new RealEstateDevelopmentException("realestate.unit_required");

        return await repo.AttributeProjectCostAsync(
            tenant, entity, actor, $"cost-attr:{key}", input with { EvidenceReference = evidence },
            sourceFact.SourceModule, sourceFact.SourceId, sourceFact.Category,
            sourceFact.Amount, sourceFact.CurrencyCode, sourceFact.EffectiveDate, ct);
    }

    public async Task<CostAllocationPreviewDto> PreviewAllocationAsync(TenantId tenant, Guid entity, PreviewCostAllocationRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var policy = RealEstateCommercialRules.NormalizeReference(input.PolicyReference, 200, "realestate.policy_reference_required");
        return await BuildAllocationPreviewAsync(tenant, entity, input.PoolId, input.DriverBasisOverride, policy, input.PriorRunId, ct);
    }

    public async Task<CostAllocationRunDto> CommitAllocationAsync(TenantId tenant, Guid entity, Guid actor, string idempotencyKey, CommitCostAllocationRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var policy = RealEstateCommercialRules.NormalizeReference(input.PolicyReference, 200, "realestate.policy_reference_required");
        var runNumber = RealEstateCommercialRules.NormalizeReference(input.RunNumber, 64, "realestate.run_number_required");

        var preview = await BuildAllocationPreviewAsync(tenant, entity, input.PoolId, input.DriverBasisOverride, policy, input.PriorRunId, ct);
        return await repo.CommitAllocationRunAsync(tenant, entity, actor, $"cost-alloc:{key}", runNumber, preview, ct);
    }

    public async Task<IReadOnlyList<CostAllocationRunDto>> ListAllocationRunsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? poolId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListAllocationRunsAsync(tenant, entity, developmentId, poolId, ct);
    }

    public async Task<CostAllocationRunDto> GetAllocationRunAsync(TenantId tenant, Guid entity, Guid runId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.GetAllocationRunAsync(tenant, entity, runId, ct)
            ?? throw new RealEstateDevelopmentException("realestate.allocation_run_not_found", 404);
    }

    public async Task<IReadOnlyList<AssignedCollectionRightDto>> ListAssignedRightsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? contractId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListAssignedRightsAsync(tenant, entity, developmentId, contractId, ct);
    }

    public async Task<AssignedCollectionRightDto> CreateAssignedRightAsync(TenantId tenant, Guid entity, Guid actor, CreateAssignedCollectionRightRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        if (input.AssignedAmount <= 0m)
            throw new RealEstateDevelopmentException("realestate.assigned_amount_invalid");
        if (input.EffectiveTo.HasValue && input.EffectiveTo.Value < input.EffectiveFrom)
            throw new RealEstateDevelopmentException("realestate.effective_dates_invalid");

        var currency = NormalizeCurrency(input.CurrencyCode);
        var authRef = RealEstateCommercialRules.NormalizeReference(input.AuthorityReference, 200, "realestate.authority_reference_required");
        var evRef = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");

        await contracts.GetDevelopmentAsync(tenant, entity, input.DevelopmentId, ct);
        var sale = await contracts.GetSaleContractAsync(tenant, entity, input.ContractId, ct);
        if (sale.DevelopmentId != input.DevelopmentId)
            throw new RealEstateDevelopmentException("realestate.contract_development_mismatch", 409);
        if (!string.Equals(sale.CurrencyCode, currency, StringComparison.OrdinalIgnoreCase))
            throw new RealEstateDevelopmentException("realestate.currency_mismatch", 409);

        if (!await directory.IsActivePartyAsync(tenant, input.BeneficiaryPartyId, null, ct))
            throw new RealEstateDevelopmentException("realestate.beneficiary_party_inactive", 409);

        return await repo.CreateAssignedRightAsync(tenant, entity, actor, input with
        {
            CurrencyCode = currency,
            AuthorityReference = authRef,
            EvidenceReference = evRef
        }, ct);
    }

    public async Task<AssignedCollectionRightDto> ReleaseAssignedRightAsync(TenantId tenant, Guid entity, Guid rightId, long expectedVersion, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ReleaseAssignedRightAsync(tenant, entity, rightId, expectedVersion, ct);
    }

    public async Task<DevelopmentCostSummaryDto> GetDevelopmentCostSummaryAsync(TenantId tenant, Guid entity, Guid developmentId, Guid actor, Guid membershipId, string? currencyCode, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var dev = await contracts.GetDevelopmentAsync(tenant, entity, developmentId, ct);
        var constructionDecision = await lifecycle.EvaluateAccessAsync(tenant, "construction", entity, false, ct);
        var snapshot = await projects.ReadAsync(tenant, entity, dev.ProjectId, actor, membershipId, true, true, false, ct);

        var (directByUnit, sharedByUnit, unallocated) = await repo.ReadCostBreakdownAsync(tenant, entity, developmentId, ct);
        var directSum = directByUnit.Values.Sum();
        var sharedSum = sharedByUnit.Values.Sum();

        var issues = new List<string>();
        string resolvedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? (snapshot is { Values.Count: > 0 } ? snapshot.Values[0].CurrencyCode : "EGP")
            : NormalizeCurrency(currencyCode);

        decimal actualCost = 0m, openCommitment = 0m, uncommittedEtc = 0m, inclusiveEtc = 0m, forecastTotal = 0m;
        if (snapshot is null)
        {
            issues.Add("PROJECTS_STATEMENT_UNAVAILABLE");
        }
        else
        {
            foreach (var v in snapshot.Values.Where(v => string.Equals(v.CurrencyCode, resolvedCurrency, StringComparison.OrdinalIgnoreCase)))
            {
                if (string.Equals(v.Kind, "ActualCost", StringComparison.OrdinalIgnoreCase))
                    actualCost += v.Amount;
                else if (string.Equals(v.Kind, "OpenCommitment", StringComparison.OrdinalIgnoreCase))
                    openCommitment += v.Amount;
                else if (string.Equals(v.Kind, "ForecastEtc", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(v.Category,"Inclusive",StringComparison.OrdinalIgnoreCase)) inclusiveEtc += v.Amount;
                    else uncommittedEtc += v.Amount;
                }
                else if (string.Equals(v.Kind, "UncommittedEtc", StringComparison.OrdinalIgnoreCase) || string.Equals(v.Kind, "EstimatedCostToComplete", StringComparison.OrdinalIgnoreCase))
                    uncommittedEtc += v.Amount;
                else if (string.Equals(v.Kind, "ForecastEac", StringComparison.OrdinalIgnoreCase) || string.Equals(v.Kind, "ForecastTotalCost", StringComparison.OrdinalIgnoreCase))
                    forecastTotal += v.Amount;
            }
            uncommittedEtc += Math.Max(0m,inclusiveEtc-openCommitment);
            if (forecastTotal == 0m && (actualCost > 0m || openCommitment > 0m || uncommittedEtc > 0m))
                forecastTotal = actualCost + openCommitment + uncommittedEtc;
        }

        return new DevelopmentCostSummaryDto(
            developmentId,
            dev.ProjectId,
            resolvedCurrency,
            actualCost,
            openCommitment,
            uncommittedEtc,
            forecastTotal,
            directSum,
            sharedSum,
            unallocated,
            constructionDecision.Allowed,
            snapshot is null ? "Partial" : "Complete",
            issues);
    }

    public async Task<IReadOnlyList<UnitCostProfitabilityDto>> GetUnitProfitabilityAsync(TenantId tenant, Guid entity, Guid developmentId, string? currencyCode, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        await contracts.GetDevelopmentAsync(tenant, entity, developmentId, ct);

        var units = await repo.ReadDevelopmentUnitsAsync(tenant, entity, developmentId, null, null, ct);
        var (directByUnit, sharedByUnit, _) = await repo.ReadCostBreakdownAsync(tenant, entity, developmentId, ct);
        var currency = string.IsNullOrWhiteSpace(currencyCode) ? "EGP" : NormalizeCurrency(currencyCode);

        var result = new List<UnitCostProfitabilityDto>(units.Count);
        foreach (var u in units)
        {
            var direct = directByUnit.GetValueOrDefault(u.UnitId);
            var shared = sharedByUnit.GetValueOrDefault(u.UnitId);
            var total = direct + shared;
            decimal? margin = u.ContractConsideration.HasValue ? u.ContractConsideration.Value - total : null;

            result.Add(new UnitCostProfitabilityDto(
                u.UnitId,
                u.UnitCode,
                currency,
                direct,
                shared,
                total,
                u.ContractConsideration,
                margin,
                IsOperationalEstimate: true,
                RecognizedAccountingProfitAvailable: false));
        }
        return result;
    }

    public async Task<DevelopmentCashForecastDto> GetCashForecastAsync(
        TenantId tenant,
        Guid entity,
        Guid developmentId,
        Guid actor,
        Guid membershipId,
        DateOnly asOfDate,
        DateOnly horizonEndDate,
        string? currencyCode,
        CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        if (horizonEndDate < asOfDate)
            throw new RealEstateDevelopmentException("realestate.forecast_horizon_invalid");

        var dev = await contracts.GetDevelopmentAsync(tenant, entity, developmentId, ct);
        var resolvedCurrency = string.IsNullOrWhiteSpace(currencyCode) ? "EGP" : NormalizeCurrency(currencyCode);
        var issues = new List<string>();

        decimal expectedCollections = 0m;
        decimal conditionalObligations = 0m;

        for (var contractPage = 1; ; contractPage++)
        {
            var saleContracts = await contracts.ListSaleContractsAsync(tenant, entity, developmentId, null, null, null, null, contractPage, 100, ct);
            foreach (var c in saleContracts.Items)
            {
                if (string.Equals(c.State, "Cancelled", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(c.CurrencyCode, resolvedCurrency, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    for (var statementPage = 1; ; statementPage++)
                    {
                        var stmt = await collections.StatementAsync(tenant, entity, c.Id, null, asOfDate, statementPage, 100, null, null, null, null, null, null, ct);
                        foreach (var item in stmt.Items)
                        {
                            if (item.DueDate is null)
                                conditionalObligations += item.Outstanding ?? item.ContractAmount;
                            else if (item.DueDate.Value >= asOfDate && item.DueDate.Value <= horizonEndDate)
                                expectedCollections += item.Outstanding ?? item.ContractAmount;
                        }
                        if (!stmt.HasMore) break;
                    }
                }
                catch (RealEstateDevelopmentException)
                {
                    issues.Add($"CONTRACT_STATEMENT_RESTRICTED:{c.ContractNumber}");
                }
            }
            if (!saleContracts.HasMore) break;
        }

        var rights = await repo.ListAssignedRightsAsync(tenant, entity, developmentId, null, ct);
        var assignedOutflow = rights
            .Where(r => r.State == "Active"
                && string.Equals(r.CurrencyCode, resolvedCurrency, StringComparison.OrdinalIgnoreCase)
                && r.EffectiveFrom <= horizonEndDate
                && (!r.EffectiveTo.HasValue || r.EffectiveTo.Value >= asOfDate))
            .Sum(r => r.AssignedAmount);

        var summary = await GetDevelopmentCostSummaryAsync(tenant, entity, developmentId, actor, membershipId, resolvedCurrency, ct);
        issues.AddRange(summary.Issues);

        var netAvailable = expectedCollections - assignedOutflow;
        var fundingGap = netAvailable - (summary.ProjectOpenCommitment + summary.ProjectUncommittedEtc);

        return new DevelopmentCashForecastDto(
            developmentId,
            asOfDate,
            horizonEndDate,
            resolvedCurrency,
            expectedCollections,
            conditionalObligations,
            assignedOutflow,
            netAvailable,
            summary.ProjectOpenCommitment,
            summary.ProjectUncommittedEtc,
            fundingGap,
            issues.Count == 0 ? "Complete" : "Partial",
            issues);
    }

    private async Task<CostAllocationPreviewDto> BuildAllocationPreviewAsync(
        TenantId tenant,
        Guid entity,
        Guid poolId,
        string? driverBasisOverride,
        string policyReference,
        Guid? priorRunId,
        CancellationToken ct)
    {
        var pool = await repo.GetPoolAsync(tenant, entity, poolId, ct)
            ?? throw new RealEstateDevelopmentException("realestate.cost_pool_not_found", 404);

        var driverBasis = string.IsNullOrWhiteSpace(driverBasisOverride) ? pool.AllocationMethod : driverBasisOverride.Trim();
        if (!AllowedAllocationMethods.Contains(driverBasis))
            throw new RealEstateDevelopmentException("realestate.allocation_method_invalid");

        var eligibleAmount = await repo.GetActivePoolNetAmountAsync(tenant, entity, poolId, ct);
        var units = await repo.ReadDevelopmentUnitsAsync(tenant, entity, pool.DevelopmentId, pool.LocationId, pool.PropertyUnitId, ct);

        CostAllocationRunDto? priorRun = null;
        if (priorRunId.HasValue)
        {
            priorRun = await repo.GetAllocationRunAsync(tenant, entity, priorRunId.Value, ct)
                ?? throw new RealEstateDevelopmentException("realestate.allocation_run_not_found", 404);
            if (priorRun.PoolId != poolId)
                throw new RealEstateDevelopmentException("realestate.allocation_prior_pool_mismatch", 409);
            if (!string.IsNullOrWhiteSpace(driverBasisOverride) && driverBasis != priorRun.DriverBasis)
                throw new RealEstateDevelopmentException("realestate.allocation_frozen_driver", 409);
            driverBasis = priorRun.DriverBasis;
        }

        var issues = new List<string>();
        var weightedUnits = new List<(Guid UnitId, string UnitCode, decimal Weight)>();
        if (priorRun is not null)
        {
            // Keep original membership and weights even when subsequent units have been added or sold.
            weightedUnits.AddRange(priorRun.Lines.Select(line => (line.PropertyUnitId, line.UnitCode, line.Weight)));
            var sold = units.Where(unit => unit.ContractConsideration.HasValue).Select(unit => unit.UnitId).ToHashSet();
            if (weightedUnits.Any(unit => sold.Contains(unit.UnitId)))
                issues.Add("SOLD_UNIT_PERIOD_POLICY_REQUIRED");
        }
        else foreach (var u in units)
        {
            var weight = driverBasis switch
            {
                "MeasuredArea" => u.MeasuredArea,
                "PlannedArea" => u.PlannedArea,
                "EqualCount" => 1m,
                "Direct" => 1m,
                "RelativeValue" => u.ContractConsideration ?? 0m,
                _ => 0m
            };
            if (weight > 0m)
                weightedUnits.Add((u.UnitId, u.UnitCode, weight));
        }

        var totalWeight = weightedUnits.Sum(w => w.Weight);
        if (weightedUnits.Count == 0 || totalWeight <= 0m)
        {
            issues.Add("NO_ELIGIBLE_WEIGHT");
            return new CostAllocationPreviewDto(
                pool.DevelopmentId, pool.Id, pool.AllocationMethod, driverBasis, pool.CurrencyCode,
                eligibleAmount, 0m, eligibleAmount, 0m, 0m, priorRun is not null, priorRunId, policyReference,
                Array.Empty<CostAllocationLineDto>(), issues);
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var rounding = await ResolveRoundingAsync(tenant, entity, pool.CurrencyCode, today, ct);

        var draftLines = new List<(Guid UnitId, string UnitCode, decimal Weight, decimal RawShare, decimal RoundedShare)>(weightedUnits.Count);
        foreach (var w in weightedUnits)
        {
            var rawShare = eligibleAmount * w.Weight / totalWeight;
            var rounded = Math.Round(rawShare, rounding.Scale, rounding.Mode);
            draftLines.Add((w.UnitId, w.UnitCode, w.Weight, rawShare, rounded));
        }

        var sumRounded = draftLines.Sum(l => l.RoundedShare);
        var residual = eligibleAmount - sumRounded;

        // Deterministic residual assignment to largest-weight unit (tie-broken by UnitCode ASC, UnitId ASC)
        var residualReceiverIndex = 0;
        for (int i = 1; i < draftLines.Count; i++)
        {
            if (draftLines[i].Weight > draftLines[residualReceiverIndex].Weight)
                residualReceiverIndex = i;
        }

        // FinalAmount on a correction is a delta. The rounded target plus residual is cumulative.
        var priorMap = priorRun?.Lines.ToDictionary(l => l.PropertyUnitId, l => l.RoundedShare + l.ResidualAdjustment)
            ?? new Dictionary<Guid, decimal>();

        var finalLines = new List<CostAllocationLineDto>(draftLines.Count);
        for (int i = 0; i < draftLines.Count; i++)
        {
            var d = draftLines[i];
            var adj = i == residualReceiverIndex ? residual : 0m;
            var targetAmount = d.RoundedShare + adj;
            var priorAmount = priorMap.GetValueOrDefault(d.UnitId, 0m);
            var emittedAmount = priorRun is not null ? targetAmount - priorAmount : targetAmount;

            finalLines.Add(new CostAllocationLineDto(
                d.UnitId,
                d.UnitCode,
                d.Weight,
                Math.Round(d.RawShare, 8, MidpointRounding.AwayFromZero),
                d.RoundedShare,
                adj,
                emittedAmount,
                pool.CurrencyCode));
        }

        var allocatedThisRun = finalLines.Sum(l => l.FinalAmount);
        return new CostAllocationPreviewDto(
            pool.DevelopmentId,
            pool.Id,
            pool.AllocationMethod,
            driverBasis,
            pool.CurrencyCode,
            eligibleAmount,
            allocatedThisRun,
            0m,
            residual,
            totalWeight,
            priorRun is not null,
            priorRunId,
            policyReference,
            finalLines,
            issues);
    }

    private async Task<ProjectStatementSourceFact?> FindProjectSourceFactAsync(
        TenantId tenant, Guid entity, Guid projectId, Guid actor, Guid membershipId, Guid sourceFactId, CancellationToken ct)
    {
        var snapshot = await projects.ReadAsync(tenant, entity, projectId, actor, membershipId, true, false, false, ct);
        if (snapshot is null) return null;
        foreach (var v in snapshot.Values.Where(v => v.Kind is "ActualCost" or "OpenCommitment"))
        {
            var page = await projects.ReadStatementSourcesAsync(tenant, entity, projectId, actor, membershipId, v.Kind, v.Category, v.CurrencyCode, 1, 100, ct);
            var match = page?.Items.FirstOrDefault(i => i.Id == sourceFactId);
            if (match is not null) return match;
        }
        return null;
    }

    private async Task<(int Scale, MidpointRounding Mode)> ResolveRoundingAsync(TenantId tenant, Guid entity, string currency, DateOnly date, CancellationToken ct)
    {
        var context = await financeBase.ResolveCalculationContextAsync(
            tenant, new LegalEntityId(entity), currency, FinancialCalculationPurpose.Accounting, date, ct);
        if (context is null)
            return (2, MidpointRounding.AwayFromZero);

        var scale = context.RoundingPolicy.MoneyScale is >= 0 and <= 4 ? context.RoundingPolicy.MoneyScale : 2;
        var rule = context.RoundingPolicy.ContextRules.FirstOrDefault(r => r.Context == FinancialRoundingContext.DocumentTotal)
            ?? (context.RoundingPolicy.ContextRules.Count > 0 ? context.RoundingPolicy.ContextRules[0] : null);
        var mode = rule?.Mode switch
        {
            FinancialRoundingMode.HalfEven => MidpointRounding.ToEven,
            FinancialRoundingMode.Down => MidpointRounding.ToZero,
            FinancialRoundingMode.Up => MidpointRounding.ToPositiveInfinity,
            _ => MidpointRounding.AwayFromZero
        };
        return (scale, mode);
    }

    private static string NormalizeCurrency(string currency)
    {
        var normalized = RealEstateCommercialRules.NormalizeReference(currency, 8, "realestate.currency_required").ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsLetter))
            throw new RealEstateDevelopmentException("realestate.currency_invalid");
        return normalized;
    }

    private async Task EnsureEnabledAsync(TenantId tenant, Guid entity, string moduleCode, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, moduleCode, entity, false, ct);
        if (!decision.Allowed)
            throw new RealEstateDevelopmentException("realestate.module_disabled", 403);
    }
}
