using Modules.Payments.DTOs;

namespace Modules.Payments.Entities;

public static class InstrumentRules
{
    public static InstrumentEvent Next(Guid series, InstrumentEvent? prior, InstrumentCommand input,
        Shared.Contracts.Banking.InstrumentBankEvidence? bank = null, InstrumentEvent? presentation = null)
    {
        if (series == Guid.Empty || (prior?.Version ?? 0) != input.ExpectedVersion ||
            input.OccurredOn == default || input.OccurredOn < prior?.OccurredOn ||
            !Valid(input.EvidenceReference) || !Valid(input.Custodian))
            throw new PaymentException("payments.instrument_conflict","Check the version, date, custody and evidence.");
        var face = input.Face ?? prior?.Face ?? throw Invalid();
        if (input.Face is not null && input.EventType is not ("Received" or "Issued" or "Replaced")) throw Invalid();
        if (face.Outgoing && face.Allocations is not null || prior != null && prior.Face.Outgoing != face.Outgoing) throw Invalid();
        if (face.InstrumentId == Guid.Empty || face.PartyId == Guid.Empty || face.Amount <= 0 || face.Maturity == default ||
            !Valid(face.Beneficiary) || !Valid(face.Bank) || face.NumberLastFour is not { Length: 4 } ||
            !face.NumberLastFour.All(char.IsAsciiDigit) || face.Currency is not { Length: 3 } || !face.Currency.All(char.IsAsciiLetterUpper))
            throw Invalid();

        if (input.TreasuryAccountId.HasValue && input.EventType != "Presented") throw Invalid();
        if (input.StatementLineId.HasValue || bank is not null)
        {
            if (bank is null || bank.StatementLineId != input.StatementLineId || presentation is not { EventType: "Presented" } ||
                presentation.SeriesId != series || presentation.Face.InstrumentId != face.InstrumentId ||
                presentation.TreasuryAccountId != bank.TreasuryAccountId || presentation.EvidenceReference != bank.Reference ||
                bank.Amount != face.Amount || bank.Currency != face.Currency ||
                bank.BookingDate < presentation.OccurredOn || bank.BookingDate > input.OccurredOn ||
                (face.Outgoing,input.EventType,bank.Direction,bank.Classification) is not
                    ((false,"ClearanceReported","Credit","Receipt") or (false,"Returned","Debit","ReturnedCheque")
                    or (true,"ClearanceReported","Debit","Payment") or (true,"Returned","Credit","ReturnedCheque")))
                throw new PaymentException("payments.instrument_bank_evidence_invalid","Check the validated bank statement against the presentation.");
        }
        var state = (prior?.State,input.EventType) switch
        {
            (null,"Received") when face.InstrumentId == series && !face.Outgoing => MaturityState(),
            (null,"Issued") when face.InstrumentId == series && face.Outgoing => "Issued",
            ("Issued","Transferred") when prior.Custodian != input.Custodian => "Issued",
            ("Received" or "PendingMaturity" or "Returned","Transferred") when prior.Custodian != input.Custodian =>
                prior.State == "Returned" ? prior.State : MaturityState(),
            ("Issued" or "Received" or "PendingMaturity","Presented") when input.OccurredOn >= face.Maturity => "Presented",
            ("Presented","Returned") => "Returned",
            ("Presented" or "AwaitingBankVerification","ClearanceReported") when bank is not null => "ClearanceEvidenceMatched",
            ("Presented","ClearanceReported") => "AwaitingBankVerification",
            ("ClearanceEvidenceMatched","Returned") when bank is not null && bank.BookingDate >= prior.BankEvidence?.BookingDate => "Returned",
            ("Returned","Returned") when bank is not null && prior.BankEvidence is null => "Returned",
            ("AwaitingBankVerification","Returned") => "Returned",
            ("Returned","Replaced") when input.Face is not null && face.InstrumentId != prior.Face.InstrumentId
                && face.PartyId == prior.Face.PartyId && face.Currency == prior.Face.Currency
                && face.Amount == prior.Face.Amount && face.Beneficiary == prior.Face.Beneficiary => face.Outgoing ? "Issued" : MaturityState(),
            ("Issued" or "Received" or "PendingMaturity" or "Returned","Cancelled") => "Cancelled",
            _ => throw Invalid()
        };
        // Physical custody and a reported bank outcome confer no posting or settlement authority.
        return new(series,input.ExpectedVersion + 1,input.EventType,state,input.OccurredOn,input.Custodian,
            input.EvidenceReference,face,input.EventType == "Replaced" ? prior!.Face.InstrumentId : null,"Restricted",
            input.TreasuryAccountId ?? bank?.TreasuryAccountId,bank);

        string MaturityState() => input.OccurredOn < face.Maturity ? "PendingMaturity" : "Received";
    }

    private static bool Valid(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static PaymentException Invalid() => new("payments.instrument_transition_invalid","Check the instrument details and allowed action.");
}
