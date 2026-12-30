using System.Globalization;
using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Hr;
using Shared.Contracts.Invoicing;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class CommissionService(
    CommissionRepository repo,
    RealEstateDevelopmentService contracts,
    CollectionService collections,
    IDirectoryCapabilities directory,
    IHumanResourcesPayrollCapability hrPayroll,
    IFinanceBaseCapabilities financeBase,
    IInvoicingSourceCapabilities invoicing,
    IReceiptStatusReader receipts,
    ICompletedPaymentSourceReader completedPayments,
    IModuleLifecycleEnforcer lifecycle,
    TimeProvider clock)
{
    private static readonly HashSet<string> AllowedBeneficiaryKinds = new(StringComparer.Ordinal)
    {
        "ExternalBroker", "InternalSalesperson", "Agency"
    };

    private static readonly HashSet<string> AllowedEarningTriggers = new(StringComparer.Ordinal)
    {
        "Signing", "CollectionThreshold", "SigningAndCollectionThreshold", "Milestone"
    };

    private static readonly HashSet<string> AllowedAttributionModes = new(StringComparer.Ordinal)
    {
        "Direct", "ExternalBroker", "Shared"
    };

    public async Task<IReadOnlyList<CommissionAgreementDto>> ListAgreementsAsync(TenantId tenant, Guid entity, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListAgreementsAsync(tenant, entity, ct);
    }

    public async Task<CommissionAgreementDto> GetAgreementAsync(TenantId tenant, Guid entity, Guid agreementId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.GetAgreementAsync(tenant, entity, agreementId, ct)
            ?? throw new RealEstateDevelopmentException("realestate.commission_agreement_not_found", 404);
    }

    public async Task<CommissionAgreementDto> CreateAgreementAsync(TenantId tenant, Guid entity, Guid actor, CreateCommissionAgreementRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var code = RealEstateCommercialRules.NormalizeReference(input.AgreementCode, 64, "realestate.agreement_code_required");
        var title = RealEstateCommercialRules.NormalizeReference(input.Title, 160, "realestate.agreement_title_required");
        var currency = NormalizeCurrency(input.CurrencyCode);
        var policyRef = RealEstateCommercialRules.NormalizeReference(input.PolicyReference, 200, "realestate.policy_reference_required");

        if (!AllowedBeneficiaryKinds.Contains(input.BeneficiaryKind))
            throw new RealEstateDevelopmentException("realestate.beneficiary_kind_invalid");

        if (input.BeneficiaryKind is "ExternalBroker" or "Agency")
        {
            if (!input.PartyId.HasValue || input.EmploymentId.HasValue)
                throw new RealEstateDevelopmentException("realestate.beneficiary_identity_invalid");
            if (!await directory.IsActivePartyAsync(tenant, input.PartyId.Value, null, ct))
                throw new RealEstateDevelopmentException("realestate.broker_party_inactive", 409);
        }
        else
        {
            if (!input.EmploymentId.HasValue || input.PartyId.HasValue)
                throw new RealEstateDevelopmentException("realestate.beneficiary_identity_invalid");
            var resolved = await hrPayroll.ResolveEmploymentIdentitiesAsync(tenant, entity, [input.EmploymentId.Value], ct);
            if (!resolved.ContainsKey(input.EmploymentId.Value))
                throw new RealEstateDevelopmentException("realestate.salesperson_not_in_entity", 409);
        }

        if (input.DevelopmentId.HasValue)
            await contracts.GetDevelopmentAsync(tenant, entity, input.DevelopmentId.Value, ct);

        ValidateVersionTerms(input.EffectiveFrom, input.EffectiveTo, input.RatePercent, input.FixedAmount,
            input.MaxCapAmount, input.EarningTrigger, input.CollectionThresholdPercent, input.SigningSharePercent);

        var normalized = input with
        {
            AgreementCode = code,
            Title = title,
            CurrencyCode = currency,
            PolicyReference = policyRef,
            ExcludedComponents = NormalizeExcludedComponents(input.ExcludedComponents)
        };

        return await repo.CreateAgreementAsync(tenant, entity, actor, normalized, ct);
    }

    public async Task<CommissionAgreementDto> AddAgreementVersionAsync(TenantId tenant, Guid entity, Guid agreementId, Guid actor, CreateCommissionAgreementVersionRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var policyRef = RealEstateCommercialRules.NormalizeReference(input.PolicyReference, 200, "realestate.policy_reference_required");
        ValidateVersionTerms(input.EffectiveFrom, input.EffectiveTo, input.RatePercent, input.FixedAmount,
            input.MaxCapAmount, input.EarningTrigger, input.CollectionThresholdPercent, input.SigningSharePercent);

        var normalized = input with
        {
            PolicyReference = policyRef,
            ExcludedComponents = NormalizeExcludedComponents(input.ExcludedComponents)
        };

        return await repo.AddAgreementVersionAsync(tenant, entity, agreementId, actor, normalized, ct);
    }

    public async Task<IReadOnlyList<ContractAttributionDto>> ListContractAttributionsAsync(TenantId tenant, Guid entity, Guid contractId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        await contracts.GetSaleContractAsync(tenant, entity, contractId, ct);
        return await repo.ListContractAttributionsAsync(tenant, entity, contractId, ct);
    }

    public async Task<ContractAttributionDto> RecordContractAttributionAsync(TenantId tenant, Guid entity, Guid contractId, Guid actor, RecordContractAttributionRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        if (!AllowedAttributionModes.Contains(input.AttributionMode))
            throw new RealEstateDevelopmentException("realestate.attribution_mode_invalid");

        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");
        var crmRef = string.IsNullOrWhiteSpace(input.CrmReference) ? null : RealEstateCommercialRules.NormalizeReference(input.CrmReference, 160, "realestate.crm_reference_invalid");
        var disputeReason = input.MarkDisputed
            ? RealEstateCommercialRules.NormalizeReason(input.DisputeReason ?? string.Empty)
            : null;

        if (input.Splits is null || input.Splits.Count == 0)
            throw new RealEstateDevelopmentException("realestate.attribution_splits_required");

        var totalSplit = input.Splits.Sum(s => s.SplitPercent);
        if (totalSplit != 100m)
            throw new RealEstateDevelopmentException("realestate.attribution_split_sum_invalid");

        var sale = await contracts.GetSaleContractAsync(tenant, entity, contractId, ct);
        var resolvedSplits = new List<(Guid AgreementId, Guid AgreementVersionId, string BeneficiaryKind, Guid? PartyId, Guid? EmploymentId, decimal SplitPercent, string RoleLabel)>(input.Splits.Count);

        foreach (var split in input.Splits)
        {
            if (split.SplitPercent <= 0m || split.SplitPercent > 100m)
                throw new RealEstateDevelopmentException("realestate.attribution_split_percent_invalid");

            var roleLabel = RealEstateCommercialRules.NormalizeReference(split.RoleLabel, 80, "realestate.role_label_required");
            var agreement = await repo.GetAgreementAsync(tenant, entity, split.AgreementId, ct)
                ?? throw new RealEstateDevelopmentException("realestate.commission_agreement_not_found", 404);

            if (agreement.State != "Active")
                throw new RealEstateDevelopmentException("realestate.commission_agreement_inactive", 409);

            if (!string.Equals(agreement.CurrencyCode, sale.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                throw new RealEstateDevelopmentException("realestate.currency_mismatch", 409);

            if (agreement.DevelopmentId.HasValue && agreement.DevelopmentId.Value != sale.DevelopmentId)
                throw new RealEstateDevelopmentException("realestate.agreement_development_mismatch", 409);

            var version = agreement.Versions
                .Where(v => v.EffectiveFrom <= sale.SignedOn && (!v.EffectiveTo.HasValue || v.EffectiveTo.Value >= sale.SignedOn))
                .OrderByDescending(v => v.VersionNumber)
                .FirstOrDefault()
                ?? throw new RealEstateDevelopmentException("realestate.commission_version_not_effective", 409);

            resolvedSplits.Add((agreement.Id, version.Id, agreement.BeneficiaryKind, agreement.PartyId, agreement.EmploymentId, split.SplitPercent, roleLabel));
        }

        var normalized = input with
        {
            CrmReference = crmRef,
            EvidenceReference = evidence,
            DisputeReason = disputeReason
        };

        return await repo.RecordContractAttributionAsync(tenant, entity, contractId, checked((int)sale.Revision), actor, normalized, resolvedSplits, ct);
    }

    public async Task<IReadOnlyList<CommissionEntitlementDto>> ListEntitlementsAsync(TenantId tenant, Guid entity, Guid? contractId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.ListEntitlementsAsync(tenant, entity, contractId, ct);
    }

    public async Task<CommissionEntitlementDto> GetEntitlementAsync(TenantId tenant, Guid entity, Guid entitlementId, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        return await repo.GetEntitlementAsync(tenant, entity, entitlementId, ct)
            ?? throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found", 404);
    }

    public async Task<IReadOnlyList<CommissionEntitlementDto>> CalculateForContractAsync(TenantId tenant, Guid entity, Guid contractId, Guid actor, string idempotencyKey, CalculateCommissionRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        _ = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");

        var sale = await contracts.GetSaleContractAsync(tenant, entity, contractId, ct);
        var attributions = await repo.ListContractAttributionsAsync(tenant, entity, contractId, ct);
        var activeAttr = attributions.FirstOrDefault(a => a.State == "Active")
            ?? throw new RealEstateDevelopmentException("realestate.attribution_required", 409);

        var rounding = await ResolveRoundingAsync(tenant, entity, sale.CurrencyCode, sale.SignedOn, ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var statement = await SafeReadContractStatementAsync(tenant, entity, contractId, today, ct);

        var items = new List<(
            Guid ContractId, Guid AttributionId, Guid SplitId, Guid AgreementId, Guid AgreementVersionId,
            string SourceOccurrenceKey, string StageCode, decimal CommissionBaseAmount, decimal ExcludedAmount,
            decimal CalculatedAmount, decimal EarnedAmount, string CurrencyCode, decimal QualifiedCollectedAmount,
            string EvidenceReference)>(activeAttr.Splits.Count);

        foreach (var split in activeAttr.Splits)
        {
            var agreement = await repo.GetAgreementAsync(tenant, entity, split.AgreementId, ct)
                ?? throw new RealEstateDevelopmentException("realestate.commission_agreement_not_found", 404);
            var version = agreement.Versions.Single(v => v.Id == split.AgreementVersionId);

            var (eligibleBase, excludedAmount) = ComputeCommissionBase(sale, version.ExcludedComponents);
            var rawTotal = version.FixedAmount ?? RoundMoney(eligibleBase * version.RatePercent / 100m, rounding);
            if (version.MaxCapAmount.HasValue && rawTotal > version.MaxCapAmount.Value)
                rawTotal = version.MaxCapAmount.Value;

            var calculated = RoundMoney(rawTotal * split.SplitPercent / 100m, rounding);
            var qualifiedCollected = ComputeQualifiedCollected(statement, version.ExcludedComponents);
            var (stageCode, earned) = EvaluateEarning(version, eligibleBase, calculated, qualifiedCollected, rounding);

            var occurrenceKey = $"{contractId:N}:{activeAttr.Id:N}:{split.Id:N}:v{version.Id:N}";
            items.Add((
                contractId, activeAttr.Id, split.Id, agreement.Id, version.Id,
                occurrenceKey, stageCode, eligibleBase, excludedAmount,
                calculated, earned, sale.CurrencyCode, qualifiedCollected, evidence));
        }

        return await repo.UpsertCalculatedEntitlementsAsync(tenant, entity, actor, items, ct);
    }

    public async Task<CommissionEntitlementDto> ProgressEntitlementAsync(TenantId tenant, Guid entity, Guid entitlementId, Guid actor, string idempotencyKey, ProgressCommissionRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");

        var ent = await GetEntitlementAsync(tenant, entity, entitlementId, ct);
        var agreement = await GetAgreementAsync(tenant, entity, ent.AgreementId, ct);
        var version = agreement.Versions.Single(v => v.Id == ent.AgreementVersionId);
        var sale = await contracts.GetSaleContractAsync(tenant, entity, ent.ContractId, ct);
        var rounding = await ResolveRoundingAsync(tenant, entity, ent.CurrencyCode, sale.SignedOn, ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var statement = await SafeReadContractStatementAsync(tenant, entity, ent.ContractId, today, ct);
        var qualifiedCollected = ComputeQualifiedCollected(statement, version.ExcludedComponents);

        string newStage;
        decimal newEarned;
        if (version.EarningTrigger == "Milestone")
        {
            newStage = "EligibleEarned";
            newEarned = ent.CalculatedAmount;
        }
        else
        {
            (newStage, newEarned) = EvaluateEarning(version, ent.CommissionBaseAmount, ent.CalculatedAmount, qualifiedCollected, rounding);
        }

        return await repo.ProgressEntitlementAsync(tenant, entity, entitlementId, actor, $"prog:{entitlementId:N}:{key}", newStage, newEarned, qualifiedCollected, evidence, ct);
    }

    public async Task<CommissionEntitlementDto> RequestSettlementAsync(TenantId tenant, Guid entity, Guid actor, Guid membershipId, Guid entitlementId, string idempotencyKey, RequestCommissionSettlementRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");

        var ent = await GetEntitlementAsync(tenant, entity, entitlementId, ct);
        if (ent.EarnedAmount <= 0m)
            throw new RealEstateDevelopmentException("realestate.commission_not_eligible", 409);

        var agreement = await GetAgreementAsync(tenant, entity, ent.AgreementId, ct);
        string ownerModule;
        string ownerReference;

        if (agreement.BeneficiaryKind is "ExternalBroker" or "Agency")
        {
            if (!agreement.PartyId.HasValue)
                throw new RealEstateDevelopmentException("realestate.beneficiary_identity_invalid", 409);

            await EnsureEnabledAsync(tenant, entity, "invoicing", ct);
            var invoiceId = await invoicing.CreateDraftFromSourceAsync(
                tenant,
                actor,
                membershipId,
                new InvoiceSourceDocumentContract(
                    "direct",
                    ent.Id,
                    "RealEstateCommission",
                    $"comm-ap:{ent.Id:N}",
                    "Payable",
                    entity,
                    null,
                    agreement.PartyId.Value,
                    null,
                    input.DocumentDate,
                    input.DocumentDate,
                    input.DocumentDate,
                    null,
                    ent.CurrencyCode,
                    "Exclusive",
                    null,
                    $"COMM-{ent.Id:N}"[..20],
                    null,
                    [
                        new InvoiceSourceLineContract(
                            null,
                            null,
                            "EA",
                            $"Broker commission {agreement.AgreementCode}",
                            "1",
                            ent.EarnedAmount.ToString("0.00##", CultureInfo.InvariantCulture),
                            null,
                            null,
                            ent.Id.ToString())
                    ],
                    null,
                    "DirectApi"),
                Guid.CreateVersion7(),
                ct);
            ownerModule = "invoicing";
            ownerReference = invoiceId.ToString();
        }
        else
        {
            if (!agreement.EmploymentId.HasValue)
                throw new RealEstateDevelopmentException("realestate.salesperson_not_in_entity", 409);
            var resolved = await hrPayroll.ResolveEmploymentIdentitiesAsync(tenant, entity, [agreement.EmploymentId.Value], ct);
            if (!resolved.ContainsKey(agreement.EmploymentId.Value))
                throw new RealEstateDevelopmentException("realestate.salesperson_not_in_entity", 409);

            // RE-G05: Internal payroll payout remains gated by Payroll owner authorization; record intent only.
            ownerModule = "hr-payroll";
            ownerReference = $"payroll-intent:{ent.Id:N}";
        }

        return await repo.RecordSettlementRequestAsync(tenant, entity, entitlementId, actor, $"settle:{entitlementId:N}:{key}", ent.EarnedAmount, ownerModule, ownerReference, evidence, ct);
    }

    public async Task<CommissionEntitlementDto> ConfirmPaymentAsync(TenantId tenant,Guid entity,Guid entitlementId,Guid actor,
        string idempotencyKey,ConfirmCommissionPaymentRequest input,CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant,entity,"real-estate-development",ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference,500,"realestate.evidence_required");
        var entitlement = await GetEntitlementAsync(tenant,entity,entitlementId,ct);
        var agreement = await GetAgreementAsync(tenant,entity,entitlement.AgreementId,ct);
        if (agreement.PartyId is not Guid party)
            throw new RealEstateDevelopmentException("realestate.commission_payment_unavailable",409);
        var payment = await completedPayments.FindCompletedPaymentAsync(tenant,entity,input.PaymentId,ct);
        if (payment is null || payment.Direction != "Outgoing" || payment.PartyId != party ||
            payment.CurrencyCode != entitlement.CurrencyCode || payment.Amount <= 0)
            throw new RealEstateDevelopmentException("realestate.commission_payment_mismatch",409);
        return await repo.RecordPaidAsync(tenant,entity,entitlementId,actor,$"paid:{entitlementId:N}:{key}",
            payment.Amount,payment.PaymentId,evidence,ct);
    }

    public async Task<CommissionEntitlementDto> RecordClawbackAsync(TenantId tenant, Guid entity, Guid entitlementId, Guid actor, string idempotencyKey, RecordCommissionClawbackRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");
        if (input.ClawbackAmount <= 0m)
            throw new RealEstateDevelopmentException("realestate.commission_clawback_invalid");

        var ent = await GetEntitlementAsync(tenant, entity, entitlementId, ct);
        var agreement = await GetAgreementAsync(tenant, entity, ent.AgreementId, ct);
        var version = agreement.Versions.Single(v => v.Id == ent.AgreementVersionId);
        if (!version.ClawbackOnCancellation)
            throw new RealEstateDevelopmentException("realestate.clawback_not_enabled", 409);

        return await repo.RecordClawbackAsync(tenant, entity, entitlementId, actor, $"clawback:{entitlementId:N}:{key}", input.ClawbackAmount, evidence, ct);
    }

    public async Task<CommissionEntitlementDto> RecordRecoveryAsync(TenantId tenant, Guid entity, Guid entitlementId, Guid actor, string idempotencyKey, RecordCommissionRecoveryRequest input, CancellationToken ct)
    {
        await EnsureEnabledAsync(tenant, entity, "real-estate-development", ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var evidence = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference, 500, "realestate.evidence_required");
        if (input.RecoveredAmount <= 0m)
            throw new RealEstateDevelopmentException("realestate.commission_recovery_invalid");

        if (input.OwnerReceiptId is not Guid receiptId)
            throw new RealEstateDevelopmentException("realestate.owner_receipt_required",409);
        var found = await receipts.ReadReceiptsAsync(tenant, entity, [receiptId], ct);
        var receipt = found.SingleOrDefault()
            ?? throw new RealEstateDevelopmentException("realestate.owner_receipt_not_found", 409);
        var entitlement = await GetEntitlementAsync(tenant,entity,entitlementId,ct);
        var agreement = await GetAgreementAsync(tenant,entity,entitlement.AgreementId,ct);
        if (!string.Equals(receipt.State, "Completed", StringComparison.Ordinal) ||
            receipt.PartyId != agreement.PartyId || receipt.Currency != entitlement.CurrencyCode ||
            receipt.Amount != input.RecoveredAmount || receipt.RefundRestricted)
            throw new RealEstateDevelopmentException("realestate.owner_receipt_mismatch",409);
        var ownerModule = "payments";
        var ownerReference = receipt.PaymentId.ToString();

        return await repo.RecordRecoveryAsync(tenant, entity, entitlementId, actor, $"recover:{entitlementId:N}:{key}", input.RecoveredAmount, ownerModule, ownerReference, evidence, ct);
    }

    private async Task<CollectionStatement?> SafeReadContractStatementAsync(TenantId tenant, Guid entity, Guid contractId, DateOnly agingDate, CancellationToken ct)
    {
        var rows = new List<StatementInstallment>();
        var evidence = new Dictionary<Guid, ReceiptStatus>();
        for (var page = 1; ; page++)
        {
            var batch = await collections.StatementAsync(tenant, entity, contractId, null, agingDate, page, 100,
                null, null, null, null, null, null, ct);
            rows.AddRange(batch.Items);
            foreach (var receipt in batch.Receipts) evidence[receipt.PaymentId] = receipt;
            if (!batch.HasMore) return batch with { Items = rows, Receipts = evidence.Values.ToArray() };
        }
    }

    private static (decimal EligibleBase, decimal ExcludedAmount) ComputeCommissionBase(SaleContractDto sale, IReadOnlyList<string> excludedComponents)
    {
        if (sale.Schedule is null || sale.Schedule.Count == 0)
            return (sale.TotalConsideration, 0m);

        var excludedSet = new HashSet<string>(excludedComponents, StringComparer.OrdinalIgnoreCase);
        decimal eligible = 0m;
        decimal excluded = 0m;
        foreach (var line in sale.Schedule)
        {
            if (excludedSet.Contains(line.ComponentCode))
                excluded += line.Amount;
            else
                eligible += line.Amount;
        }
        return (eligible, excluded);
    }

    private static decimal ComputeQualifiedCollected(CollectionStatement? statement, IReadOnlyList<string> excludedComponents)
    {
        if (statement is null) throw new RealEstateDevelopmentException("realestate.receivable_unavailable",409);
        var verified = statement.Receipts.ToDictionary(r => r.PaymentId);
        var seen = new HashSet<Guid>();
        var excludedSet = new HashSet<string>(excludedComponents, StringComparer.OrdinalIgnoreCase);
        decimal collected = 0m;
        foreach (var item in statement.Items)
        {
            if (excludedSet.Contains(item.Component)) continue;
            if (item.Source is not { } source || item.Coverage != "Verified") continue;
            foreach (var application in source.Applications)
            {
                if (application.CreditType != "Payment" || application.ReversedOn.HasValue ||
                    application.AppliedOn > statement.AgingDate || !Guid.TryParse(application.CreditReference, out var id) ||
                    !verified.TryGetValue(id, out var receipt) || receipt.State != "Completed" ||
                    receipt.PaymentDate > statement.AgingDate || receipt.RefundRestricted ||
                    receipt.CreditItemId != application.CreditItemId || receipt.Currency != item.Currency ||
                    receipt.PartyId != source.Obligation.BuyerId || !seen.Add(application.ApplicationId)) continue;
                collected += application.Applied;
            }
        }
        return collected;
    }

    private static (string StageCode, decimal EarnedAmount) EvaluateEarning(
        CommissionAgreementVersionDto version,
        decimal eligibleBase,
        decimal calculated,
        decimal qualifiedCollected,
        (int Scale, MidpointRounding Mode) rounding)
    {
        if (version.EarningTrigger == "Signing")
        {
            var share = version.SigningSharePercent ?? 100m;
            var earned = RoundMoney(calculated * share / 100m, rounding);
            return (earned > 0m ? "EligibleEarned" : "Calculated", earned);
        }

        if (version.EarningTrigger == "CollectionThreshold")
        {
            var thresholdPct = version.CollectionThresholdPercent ?? 100m;
            var required = RoundMoney(eligibleBase * thresholdPct / 100m, rounding);
            if (eligibleBase > 0m && qualifiedCollected >= required)
                return ("EligibleEarned", calculated);
            return ("Calculated", 0m);
        }
        if (version.EarningTrigger == "SigningAndCollectionThreshold")
        {
            var signingShare = version.SigningSharePercent ?? 0m;
            var signingEarned = RoundMoney(calculated * signingShare / 100m, rounding);
            var required = RoundMoney(eligibleBase * (version.CollectionThresholdPercent ?? 100m) / 100m, rounding);
            var earned = eligibleBase > 0m && qualifiedCollected >= required ? calculated : signingEarned;
            return (earned > 0m ? "EligibleEarned" : "Calculated", earned);
        }

        return ("Calculated", 0m);
    }

    private async Task<(int Scale, MidpointRounding Mode)> ResolveRoundingAsync(TenantId tenant, Guid entity, string currency, DateOnly date, CancellationToken ct)
    {
        var context = await financeBase.ResolveCalculationContextAsync(
            tenant, new LegalEntityId(entity), currency, FinancialCalculationPurpose.Sales, date, ct);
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

    private static decimal RoundMoney(decimal value, (int Scale, MidpointRounding Mode) rounding) =>
        Math.Round(value, rounding.Scale, rounding.Mode);

    private static string NormalizeCurrency(string currency)
    {
        var normalized = RealEstateCommercialRules.NormalizeReference(currency, 8, "realestate.currency_required").ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsLetter))
            throw new RealEstateDevelopmentException("realestate.currency_invalid");
        return normalized;
    }

    private static string[] NormalizeExcludedComponents(IReadOnlyList<string>? components)
    {
        if (components is null || components.Count == 0) return Array.Empty<string>();
        return components
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void ValidateVersionTerms(
        DateOnly effectiveFrom, DateOnly? effectiveTo, decimal ratePercent, decimal? fixedAmount,
        decimal? maxCapAmount, string earningTrigger, decimal? collectionThresholdPercent, decimal? signingSharePercent)
    {
        if (effectiveTo.HasValue && effectiveTo.Value < effectiveFrom)
            throw new RealEstateDevelopmentException("realestate.effective_dates_invalid");
        if (ratePercent < 0m || ratePercent > 100m)
            throw new RealEstateDevelopmentException("realestate.rate_invalid");
        if (fixedAmount.HasValue && fixedAmount.Value < 0m)
            throw new RealEstateDevelopmentException("realestate.fixed_amount_invalid");
        if (maxCapAmount.HasValue && maxCapAmount.Value < 0m)
            throw new RealEstateDevelopmentException("realestate.cap_amount_invalid");
        if (!AllowedEarningTriggers.Contains(earningTrigger))
            throw new RealEstateDevelopmentException("realestate.earning_trigger_invalid");
        if (earningTrigger is "CollectionThreshold" or "SigningAndCollectionThreshold" &&
            (!collectionThresholdPercent.HasValue || collectionThresholdPercent.Value <= 0m || collectionThresholdPercent.Value > 100m))
            throw new RealEstateDevelopmentException("realestate.collection_threshold_invalid");
        if (earningTrigger == "SigningAndCollectionThreshold" &&
            (!signingSharePercent.HasValue || signingSharePercent.Value <= 0m || signingSharePercent.Value >= 100m))
            throw new RealEstateDevelopmentException("realestate.signing_share_invalid");
        if (signingSharePercent.HasValue && (signingSharePercent.Value < 0m || signingSharePercent.Value > 100m))
            throw new RealEstateDevelopmentException("realestate.signing_share_invalid");
    }

    private async Task EnsureEnabledAsync(TenantId tenant, Guid entity, string moduleCode, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, moduleCode, entity, false, ct);
        if (!decision.Allowed)
            throw new RealEstateDevelopmentException("realestate.module_disabled", 403);
    }
}
