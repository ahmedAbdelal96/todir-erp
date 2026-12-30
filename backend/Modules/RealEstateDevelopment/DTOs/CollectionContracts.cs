namespace Modules.RealEstateDevelopment.DTOs;

public sealed record IssuedObligation(Guid ContractId, int Revision, int Sequence, Guid InvoiceId,
    Guid OpenItemId, Guid BuyerId, string Evidence);
public sealed record InstallmentAllocation(Guid ContractId, int Revision, int Sequence, decimal Amount);
public sealed record ApplyInstallmentReceipt(Guid PaymentId, DateOnly ApplicationDate, DateOnly SettlementDate,
    IReadOnlyList<InstallmentAllocation> Lines, Guid? ReservationId = null);
public sealed record CollectionPosition(IssuedObligation Obligation, string Currency, decimal Original,
    decimal Settled, decimal Outstanding, DateOnly DueDate, string? ScheduleReference, long OwnerVersion,
    IReadOnlyList<Shared.Contracts.Subledger.ApplicationEvidence> Applications);
