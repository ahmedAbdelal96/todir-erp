using System.Globalization;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Repositories;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Services;

public sealed class CustomerReceiptApplications(PaymentsRepository repository, PaymentsService payments) : ICustomerReceiptApplications
{
    public async Task<ReceiptApplicationOutcome> ApplyAsync(TenantId tenant, Guid actor, Guid membership,
        Guid correlation, ApplyCustomerReceipt request, CancellationToken ct)
    {
        var source = await repository.GetAsync(tenant, request.EntityId, null, request.PaymentId, ct);
        if (source is not { State: PaymentBusinessState.Completed, Direction: PaymentDirection.Incoming,
                Type: PaymentType.CustomerReceipt or PaymentType.CustomerAdvance, Method: PaymentMethod.Cash or PaymentMethod.BankTransfer }
            || source.PartyId != request.PartyId || source.CurrencyCode != request.Currency
            || request.ApplicationDate < source.PostingDate || request.SettlementDate < source.PaymentDate)
            return new(null, "payments.receipt_unavailable");
        try
        {
            var lines = request.Targets.Select(t => new ApplyPaymentLineRequest(t.OpenItemId,
                t.Amount.ToString(CultureInfo.InvariantCulture))).ToArray();
            var result = await payments.ApplyToPaymentAsync(tenant, actor, membership, correlation, request.EntityId,
                source.BranchId, source.Id, new(request.ApplicationDate, request.SettlementDate, lines), request.OperationKey, ct);
            return new(result, null);
        }
        catch (PaymentException error) { return new(null, error.Code); }
    }
}
