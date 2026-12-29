using Modules.Payments.DTOs;

namespace Modules.Payments.Entities;

public static class InstrumentRules
{
    public static InstrumentEvent Next(Guid series, InstrumentEvent? prior, InstrumentCommand input)
    {
        if (series == Guid.Empty || (prior?.Version ?? 0) != input.ExpectedVersion ||
            input.OccurredOn == default || input.OccurredOn < prior?.OccurredOn ||
            !Valid(input.EvidenceReference) || !Valid(input.Custodian))
            throw new PaymentException("payments.instrument_conflict","Check the version, date, custody and evidence.");
        var face = input.Face ?? prior?.Face ?? throw Invalid();
        if (input.Face is not null && input.EventType is not ("Received" or "Replaced")) throw Invalid();
        if (face.InstrumentId == Guid.Empty || face.PartyId == Guid.Empty || face.Amount <= 0 || face.Maturity == default ||
            !Valid(face.Beneficiary) || !Valid(face.Bank) || face.NumberLastFour is not { Length: 4 } ||
            !face.NumberLastFour.All(char.IsAsciiDigit) || face.Currency is not { Length: 3 } || !face.Currency.All(char.IsAsciiLetterUpper))
            throw Invalid();

        var state = (prior?.State,input.EventType) switch
        {
            (null,"Received") when face.InstrumentId == series => MaturityState(),
            ("Received" or "PendingMaturity" or "Returned","Transferred") when prior.Custodian != input.Custodian =>
                prior.State == "Returned" ? prior.State : MaturityState(),
            ("Received" or "PendingMaturity","Presented") when input.OccurredOn >= face.Maturity => "Presented",
            ("Presented","Returned") => "Returned",
            ("Presented","ClearanceReported") => "AwaitingBankVerification",
            ("AwaitingBankVerification","Returned") => "Returned",
            ("Returned","Replaced") when input.Face is not null && face.InstrumentId != prior.Face.InstrumentId
                && face.PartyId == prior.Face.PartyId && face.Currency == prior.Face.Currency
                && face.Amount == prior.Face.Amount && face.Beneficiary == prior.Face.Beneficiary => MaturityState(),
            ("Received" or "PendingMaturity" or "Returned","Cancelled") => "Cancelled",
            _ => throw Invalid()
        };
        // Physical custody and a reported bank outcome confer no posting or settlement authority.
        return new(series,input.ExpectedVersion + 1,input.EventType,state,input.OccurredOn,input.Custodian,
            input.EvidenceReference,face,input.EventType == "Replaced" ? prior!.Face.InstrumentId : null,"Restricted");

        string MaturityState() => input.OccurredOn < face.Maturity ? "PendingMaturity" : "Received";
    }

    private static bool Valid(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static PaymentException Invalid() => new("payments.instrument_transition_invalid","Check the instrument details and allowed action.");
}
