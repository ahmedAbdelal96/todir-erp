using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Modules.RealEstateDevelopment.DTOs;
using Shared.Contracts.FinanceBase;

namespace Modules.RealEstateDevelopment.Services;

public static class RealEstateCommercialRules
{
    public static ContractScheduleInput ResolveSignedMaturity(ContractScheduleInput line, DateOnly signedOn)
    {
        if (line.Calendar is { } calendar)
        {
            // Anchor each occurrence independently so February cannot shift subsequent installments.
            if (calendar.MonthsFromSignature > (9999 - signedOn.Year) * 12 + 12 - signedOn.Month)
                throw new RealEstateDevelopmentException("realestate.contract_schedule_due_date_invalid");
            var date = signedOn.AddMonths(calendar.MonthsFromSignature);
            return line with
            {
                DueDate = calendar.RollRule == "MonthEnd"
                    ? new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month))
                    : date
            };
        }
        // The signed snapshot stores the basis. An offer's price date is not a contract date.
        if (line.DueDateBasis != "ContractDate" || line.DueDate.HasValue) return line;
        var days = line.DaysAfterBasis ?? 0;
        if (days is < 0 or > 36500 || days > DateOnly.MaxValue.DayNumber - signedOn.DayNumber)
            throw new RealEstateDevelopmentException("realestate.contract_schedule_due_date_invalid");
        return line with { DueDate = signedOn.AddDays(days) };
    }

    public static readonly HashSet<string> SupportedUnitTypes =
        ["Apartment", "Villa", "Commercial", "Plot", "Building", "LandParcel", "Other"];

    public static readonly HashSet<string> SupportedPurposes =
        ["Residential", "Commercial", "Mixed", "Land", "Other"];

    public static bool IsPaymentPlanComplete(IReadOnlyCollection<PaymentPlanLineInput> lines)
    {
        if (lines.Count == 0 || lines.Select(line => line.Sequence).Distinct().Count() != lines.Count)
            return false;

        var residualCount = lines.Count(line => line.AllocationKind == "Residual");
        if (residualCount > 1)
            return false;

        var percentageTotal = lines.Sum(line => line.Percentage ?? 0m);
        if (percentageTotal > 100m)
            return false;

        return residualCount == 1
            || (lines.All(line => line.AllocationKind == "Percentage") && percentageTotal == 100m);
    }

    public static decimal RoundMoney(FinancialCalculationContextSnapshotContract context, decimal amount)
    {
        var mode = context.RoundingPolicy.ContextRules
            .FirstOrDefault(rule => rule.Context == FinancialRoundingContext.PaymentScheduleLine)?.Mode
            ?? throw new RealEstateDevelopmentException("realestate.rounding_policy_unavailable", 409);

        return Math.Round(amount, context.RoundingPolicy.MoneyScale, mode switch
        {
            FinancialRoundingMode.HalfEven => MidpointRounding.ToEven,
            FinancialRoundingMode.Down => MidpointRounding.ToZero,
            FinancialRoundingMode.Up => MidpointRounding.AwayFromZero,
            _ => MidpointRounding.AwayFromZero
        });
    }

    public static IReadOnlyList<OfferScheduleLine> CalculateOfferSchedule(
        FinancialCalculationContextSnapshotContract context,
        string currency,
        decimal total,
        DateOnly priceDate,
        IReadOnlyList<PaymentPlanLineInput> lines)
    {
        if (lines.Count == 0)
            throw new RealEstateDevelopmentException("realestate.payment_plan_unavailable", 409);

        var amounts = new decimal[lines.Count];
        var residual = -1;
        var allocated = 0m;

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.AllocationKind == "Residual")
            {
                residual = index;
                continue;
            }

            amounts[index] = RoundMoney(context,
                line.AllocationKind == "FixedAmount"
                    ? line.Amount!.Value
                    : total * line.Percentage!.Value / 100m);
            allocated += amounts[index];
        }

        if (residual >= 0)
            amounts[residual] = RoundMoney(context, total - allocated);

        if (amounts.Any(amount => amount < 0) || RoundMoney(context, amounts.Sum()) != total)
            throw new RealEstateDevelopmentException("realestate.payment_plan_total_mismatch", 409);

        return lines.Select((line, index) => new OfferScheduleLine(
            line.Sequence,
            line.ComponentCode,
            line.AllocationKind,
            amounts[index],
            currency,
            line.DueDateBasis == "FixedDate"
                ? line.DueDate
                : line.DueDateBasis == "ContractDate" && line.DaysAfterBasis is { } days
                    ? priceDate.AddDays(days)
                    : null,
            line.DueDateBasis)).ToArray();
    }

    public static NormalizedPriceRule NormalizePriceRule(PriceRuleInput rule)
    {
        var scope = (rule.ScopeKind ?? "").Trim();
        var valid = scope switch
        {
            "Development" => rule.ScopeReference is null && rule.UnitType is null,
            "UnitType" => rule.ScopeReference is null && !string.IsNullOrWhiteSpace(rule.UnitType) && SupportedUnitTypes.Contains(rule.UnitType),
            "Location" or "Unit" => rule.ScopeReference is { } reference && reference != Guid.Empty && rule.UnitType is null,
            _ => false
        };
        if (!valid) throw new RealEstateDevelopmentException("realestate.price_scope_invalid");
        var hasFixed = rule.FixedPrice.HasValue;
        var hasArea = rule.AreaRate.HasValue;
        if (hasFixed == hasArea || rule.FixedPrice is < 0 || rule.AreaRate is < 0 || rule.IncludedPremium < 0)
            throw new RealEstateDevelopmentException("realestate.price_amount_invalid");
        if (hasArea && rule.AreaBasis is not ("Planned" or "Measured"))
            throw new RealEstateDevelopmentException("realestate.price_area_basis_invalid");
        if (!hasArea && rule.AreaBasis is not null)
            throw new RealEstateDevelopmentException("realestate.price_area_basis_invalid");

        var priority = scope switch
        {
            "Development" => (short)1,
            "UnitType" => (short)2,
            "Location" => (short)3,
            "Unit" => (short)4,
            _ => throw new RealEstateDevelopmentException("realestate.price_scope_invalid")
        };

        return new(scope, rule.ScopeReference, rule.UnitType, rule.FixedPrice, rule.AreaRate, rule.AreaBasis, rule.IncludedPremium, priority);
    }

    public static PaymentPlanLineInput NormalizePlanLine(PaymentPlanLineInput line)
    {
        if (line.Sequence < 1 || line.Sequence > 200)
            throw new RealEstateDevelopmentException("realestate.payment_plan_sequence_invalid");
        if (line.AllocationKind is not ("FixedAmount" or "Percentage" or "Residual"))
            throw new RealEstateDevelopmentException("realestate.payment_plan_allocation_invalid");
        if ((line.AllocationKind == "FixedAmount" && (line.Amount is null or <= 0 || line.Percentage is not null))
            || (line.AllocationKind == "Percentage" && (line.Percentage is null or <= 0 or > 100 || line.Amount is not null))
            || (line.AllocationKind == "Residual" && (line.Amount is not null || line.Percentage is not null)))
            throw new RealEstateDevelopmentException("realestate.payment_plan_allocation_invalid");
        if (line.DueDateBasis is not ("FixedDate" or "ContractDate" or "Handover" or "CustomEvent"))
            throw new RealEstateDevelopmentException("realestate.payment_plan_due_basis_invalid");
        if ((line.DueDateBasis == "FixedDate") != line.DueDate.HasValue || line.DaysAfterBasis is < 0 or > 36500)
            throw new RealEstateDevelopmentException("realestate.payment_plan_due_date_invalid");
        var component = (line.ComponentCode ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(component, "^[A-Z][A-Z0-9_]{0,39}$", RegexOptions.CultureInvariant))
            throw new RealEstateDevelopmentException("realestate.payment_plan_component_invalid");
        return line with { ComponentCode = component };
    }

    public static ContractPartyInput NormalizeContractParty(ContractPartyInput party)
    {
        var role = (party.RoleCode ?? "").Trim();
        if (role is not ("Buyer" or "CoBuyer" or "Representative" or "Beneficiary" or "Payer"))
            throw new RealEstateDevelopmentException("realestate.contract_party_role_invalid");
        var liability = (party.LiabilityBasis ?? "").Trim();
        if (liability is not ("Unspecified" or "Individual" or "Joint" or "Several" or "JointAndSeveral" or "Other"))
            throw new RealEstateDevelopmentException("realestate.contract_liability_basis_invalid");
        if (party.OwnershipShare is < 0 or > 100)
            throw new RealEstateDevelopmentException("realestate.contract_ownership_shares_invalid");
        return party with
        {
            RoleCode = role,
            LiabilityBasis = liability,
            AuthorityReference = NormalizeOptionalReference(party.AuthorityReference, 500)
        };
    }

    public static ContractScheduleInput NormalizeContractSchedule(ContractScheduleInput line)
    {
        if (line.Sequence < 1 || line.Amount < 0)
            throw new RealEstateDevelopmentException("realestate.contract_schedule_invalid");
        var basis = (line.DueDateBasis ?? "").Trim();
        if (basis is not ("FixedDate" or "ContractDate" or "EventTriggered" or "RecurringCalendar"))
            throw new RealEstateDevelopmentException("realestate.contract_schedule_due_basis_invalid");
        if (line.TriggerReference != null)
        {
            if (basis != "EventTriggered") throw new RealEstateDevelopmentException("realestate.contract_schedule_due_basis_invalid");
            line = line with { TriggerReference = NormalizeReference(line.TriggerReference,200,"realestate.trigger_required") };
        }
        if ((basis == "RecurringCalendar") != (line.Calendar is not null) ||
            line.Calendar is { MonthsFromSignature: < 0 or > 1200 } or { RollRule: not ("MonthEnd" or "SameDayOrLast") })
            throw new RealEstateDevelopmentException("realestate.contract_schedule_due_date_invalid");
        if ((basis == "FixedDate") != line.DueDate.HasValue ||
            line.DaysAfterBasis is < 0 or > 36500 || (basis != "ContractDate" && line.DaysAfterBasis.HasValue))
            throw new RealEstateDevelopmentException("realestate.contract_schedule_due_date_invalid");
        var component = NormalizeCode(line.ComponentCode);
        return line with { CurrencyCode = NormalizeCurrency(line.CurrencyCode), DueDateBasis = basis, ComponentCode = component };
    }

    public static string NormalizeKey(string value)
    {
        var result = value?.Trim();
        if (string.IsNullOrWhiteSpace(result) || result.Length > 200)
            throw new RealEstateDevelopmentException("realestate.idempotency_key_invalid");
        return result;
    }

    public static string NormalizeCode(string value)
    {
        var result = (value ?? "").Trim().ToUpperInvariant();
        if (result.Length is < 1 or > 40 || result.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' or '/')))
            throw new RealEstateDevelopmentException("realestate.code_invalid");
        return result;
    }

    public static string NormalizeName(string value)
    {
        var result = string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (result.Length is < 2 or > 160)
            throw new RealEstateDevelopmentException("realestate.display_name_invalid");
        return result;
    }

    public static string NormalizeJurisdiction(string value)
    {
        var result = (value ?? "").Trim().ToUpperInvariant();
        if (result.Length is < 2 or > 11 || !Regex.IsMatch(result, "^[A-Z]{2}(-[A-Z0-9]{1,8})?$", RegexOptions.CultureInvariant))
            throw new RealEstateDevelopmentException("realestate.jurisdiction_invalid");
        return result;
    }

    public static string? NormalizeOptionalReference(string? value, int max)
    {
        var result = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (result?.Length > max)
            throw new RealEstateDevelopmentException("realestate.reference_invalid");
        return result;
    }

    public static string NormalizeReference(string? value, int max, string code)
    {
        var result = NormalizeOptionalReference(value, max);
        return !string.IsNullOrWhiteSpace(result) ? result : throw new RealEstateDevelopmentException(code);
    }

    public static string NormalizeReason(string value)
    {
        var result = string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (result.Length is < 3 or > 500)
            throw new RealEstateDevelopmentException("realestate.reason_invalid");
        return result;
    }

    public static string NormalizeCurrency(string value)
    {
        var result = (value ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(result, "^[A-Z]{3}$", RegexOptions.CultureInvariant))
            throw new RealEstateDevelopmentException("realestate.currency_invalid");
        return result;
    }

    public static string NormalizeReservationNumber(string value)
    {
        var result = (value ?? "").Trim().ToUpperInvariant();
        if (result.Length is < 4 or > 40 || !Regex.IsMatch(result, "^[A-Z0-9][A-Z0-9._/-]{2,39}$", RegexOptions.CultureInvariant))
            throw new RealEstateDevelopmentException("realestate.reservation_number_invalid");
        return result;
    }

    public static string Hash<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)))).ToLowerInvariant();
}

public sealed record NormalizedPriceRule(
    string ScopeKind,
    Guid? ScopeReference,
    string? UnitType,
    decimal? FixedPrice,
    decimal? AreaRate,
    string? AreaBasis,
    decimal IncludedPremium,
    short Priority);
