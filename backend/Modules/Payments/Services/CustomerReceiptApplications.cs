using System.Globalization;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Repositories;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Services;

public sealed class CustomerReceiptApplications(PaymentsRepository repository, PaymentsService payments,
    ICustomerCreditReader credits, Shared.Contracts.FinanceBase.IFinanceBaseCapabilities finance) : ICustomerReceiptApplications
{
    public async Task<CreditHoldStatus?> ReserveAsync(TenantId tenant, Guid entity, Guid actor, string key, CreditHold hold,
        Guid buyer, string currency, decimal ceiling, CancellationToken ct)
    {
        var source = await repository.GetAsync(tenant,entity,null,hold.PaymentId,ct);
        if (source is not { State: PaymentBusinessState.Completed, Direction: PaymentDirection.Incoming,
                Type: PaymentType.CustomerReceipt or PaymentType.CustomerAdvance, Method: PaymentMethod.Cash or PaymentMethod.BankTransfer }
            || source.PartyId != buyer || source.CurrencyCode != currency) return null;
        var context = await finance.ResolveCalculationContextAsync(tenant,new(entity),currency,
            Shared.Contracts.FinanceBase.FinancialCalculationPurpose.Accounting,source.PostingDate,ct);
        if (context is null || decimal.Round(hold.Amount,context.RoundingPolicy.MoneyScale) != hold.Amount) return null;
        try
        {
            return await repository.ApplyWhilePaymentLockedAsync(tenant,entity,source.Id,
                token => credits.ChangeAsync(tenant,entity,actor,key,hold,buyer,currency,ceiling,false,token),ct);
        }
        catch (PaymentException) { return null; }
    }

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
                source.BranchId, source.Id, new(request.ApplicationDate, request.SettlementDate, lines), request.OperationKey, ct,request.Hold);
            return new(result, null);
        }
        catch (PaymentException error) { return new(null, error.Code); }
    }
}
