namespace Modules.RealEstateDevelopment.DTOs;

public sealed record RecordHandoverEvent(string EventKind, DateOnly OccurredOn, string EvidenceReference,
    Guid? SupportCaseId = null, DateOnly? AppointmentOn = null, Guid? RecipientPartyId = null,
    string? AuthorityReference = null, string? ChecklistReference = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? FileRef = null);
public sealed record HandoverUpload(string FileName, string ContentType, long SizeBytes);
public sealed record HandoverEvent(Guid Id, Guid ContractId, int ContractRevision, Guid PropertyRightId,
    string EventKind, DateOnly OccurredOn, string EvidenceReference, Guid? SupportCaseId,
    string ProjectState, DateTimeOffset RecordedAt, DateOnly? AppointmentOn = null,
    Guid? RecipientPartyId = null, string? AuthorityReference = null, string? ChecklistReference = null,
    Guid? FileRef = null, string? FileSha256 = null);
public sealed record HandoverPosition(Guid ContractId, string PossessionState, bool ClearanceRecorded,
    decimal? IssuedOutstanding, string FinancialCoverage, string ProjectState,
    IReadOnlyList<HandoverEvent> Events, DateOnly? AppointmentOn = null,
    decimal UnissuedMaturedAmount = 0m, decimal UnissuedFutureAmount = 0m,
    decimal ConditionalAmount = 0m, string ReadinessCoverage = "ProjectStateOnly",
    string ClearanceCoverage = "EvidenceOnly");
