using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed class ConstructionSiteTransitions(ConstructionStore store,IProjectStatementReader projects,IAuditWriter audit,
    Shared.Contracts.Platform.IPlatformFileReferenceCapability? files = null,
    Shared.Contracts.Expenses.IExpenseConstructionSourceReader? expenseSources = null,
    Shared.Contracts.Purchasing.IPurchasingReadCapabilities? purchaseSources = null,
    Shared.Contracts.Inventory.IInventoryCapabilities? inventorySources = null,
    Shared.Contracts.Catalog.ICatalogCapabilities? catalog = null,
    Shared.Contracts.Expenses.IExpenseConstructionPurchaseCapability? cashPurchaseExpenses = null,
    Shared.Contracts.Subledger.ISubledgerInvoiceStatementReader? subledgerInvoices = null,
    Shared.Contracts.Purchasing.IConstructionPurchaseWorkflowCapability? purchaseWorkflow = null,
    Shared.Contracts.Invoicing.IConstructionSupplierInvoiceWorkflowCapability? supplierInvoiceWorkflow = null,
    Shared.Contracts.Payments.IConstructionSupplierPaymentCapability? supplierPayments = null,
    Shared.Contracts.Invoicing.IInvoicingSourceCapabilities? invoiceSources = null,
    Shared.Contracts.Payments.ICompletedPaymentSourceReader? completedPayments = null,
    Shared.Contracts.Invoicing.IInvoiceComplianceSnapshotCapability? invoiceSnapshots = null,
    Shared.Contracts.Subledger.ISubledgerCapabilities? subledger = null)
{
    public async Task<ConstructionCashPurchaseResult> CreateCashPurchaseAsync(TenantId tenant, Guid entity, Guid siteId,
        Guid actor, Guid membership, ConstructionCashPurchaseRequest request, string rawKey, CancellationToken ct)
    {
        if (request.PurchaseKind is not ("ServiceExpense" or "Goods") || request.ProjectId == Guid.Empty || request.Amount <= 0
            || string.IsNullOrWhiteSpace(request.CurrencyCode) || request.CurrencyCode.Trim().Length != 3
            || string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 180)
            throw new ConstructionException("construction.cash_purchase_invalid");
        var site = await GetAsync(tenant, entity, siteId, actor, membership, ct);
        if (site is null) throw new ConstructionException("construction.site_not_found");
        if (site.State is not ("Draft" or "Active")) throw new ConstructionException("construction.site_not_operational");
        if (site.ProjectId != request.ProjectId || await projects.FindAsync(tenant, entity, request.ProjectId, actor, membership, ct) is null)
            throw new ConstructionException("construction.cash_purchase_project_scope_invalid");
        var isService = request.PurchaseKind == "ServiceExpense";
        if (isService && (cashPurchaseExpenses is null || request.CategoryVersionId is null || request.CategoryVersionId == Guid.Empty
            || string.IsNullOrWhiteSpace(request.MerchantName) || request.MerchantName.Trim().Length > 160
            || request.PaymentSource is not ("CompanyPaid" or "PettyCash")))
            throw new ConstructionException("construction.cash_purchase_invalid");
        if (!isService && (supplierInvoiceWorkflow is null || supplierPayments is null
            || request.PurchaseOrderId is null && (inventorySources is null || invoiceSources is null || request.SupplierPartyId is null
                || request.DirectGoodsLines is null || request.DirectGoodsLines.Count == 0)
            || request.PurchaseOrderId is not null && (purchaseWorkflow is null || purchaseSources is null
                || request.ReceiptLines is null || request.ReceiptLines.Count == 0)
            || request.SupplierInvoiceId is null && (string.IsNullOrWhiteSpace(request.SupplierInvoiceNumber)
                || request.SupplierInvoiceNumber.Trim().Length > 100)
            || request.ExistingPaymentId is null && (request.PaymentAccountId is null || request.PaymentAccountId == Guid.Empty || request.PaymentDate is null)
            || request.ExistingPaymentId is null && request.PaymentMethod is not ("Cash" or "BankTransfer" or "Cheque" or "Card" or "PaymentGateway" or "Wallet" or "Other")))
            throw new ConstructionException("construction.cash_purchase_invalid");
        Shared.Contracts.Purchasing.ConstructionPurchaseOrderSnapshot? selectedOrder = null;
        if (!isService && request.PurchaseOrderId is { } initialOrderId)
        {
            selectedOrder = await purchaseWorkflow!.GetPurchaseOrderAsync(tenant,entity,initialOrderId,ct)
                ?? throw new ConstructionException("construction.purchase_order_not_found");
            if(selectedOrder.LegalEntityId!=entity || selectedOrder.ProjectId!=site.ProjectId)
                throw new ConstructionException("construction.purchase_order_scope_invalid");
        }
        var key = Key(rawKey);
        var normalized = request with { MerchantName = request.MerchantName?.Trim() ?? string.Empty, CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(), BusinessPurpose = request.BusinessPurpose?.Trim(), SupplierInvoiceNumber = request.SupplierInvoiceNumber?.Trim() };
        var hash = Hash(normalized);
        await store.InScopeAsync(tenant, entity, true, async (c,t) =>
        {
            await ExecuteAsync(c,t,"""
                insert into business_construction.construction_site_cash_purchase
                  (tenant_id,id,legal_entity_id,site_id,request_key,payload_hash,purchase_kind,project_id,category_version_id,
                   merchant_name,expense_date,amount,currency_code,payment_source,business_purpose,actor_id,purchase_order_id,purchase_order_version)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18)
                on conflict (tenant_id,legal_entity_id,request_key) do nothing
                """,ct,tenant.Value,Guid.CreateVersion7(),entity,siteId,key,hash,normalized.PurchaseKind,normalized.ProjectId,
                (object?)normalized.CategoryVersionId??DBNull.Value,normalized.MerchantName,normalized.ExpenseDate,normalized.Amount,normalized.CurrencyCode,
                isService ? normalized.PaymentSource : "SupplierPayment",(object?)normalized.BusinessPurpose??DBNull.Value,actor,
                (object?)selectedOrder?.Id??DBNull.Value,(object?)selectedOrder?.Version??DBNull.Value);
            await using var prior = Command(c,t,"select site_id,payload_hash from business_construction.construction_site_cash_purchase where tenant_id=$1 and legal_entity_id=$2 and request_key=$3",tenant.Value,entity,key);
            Guid persistedSiteId; string persistedHash;
            await using (var reader=await prior.ExecuteReaderAsync(ct))
            {
                if(!await reader.ReadAsync(ct)) throw new ConstructionException("construction.cash_purchase_persistence_failed");
                persistedSiteId=reader.GetGuid(0); persistedHash=reader.GetString(1);
            }
            if(persistedSiteId!=siteId) throw new ConstructionException("construction.idempotency_site_conflict");
            if (!string.Equals(persistedHash, hash, StringComparison.Ordinal))
                throw new ConstructionException("construction.idempotency_conflict");
            return true;
        },ct);
        var progress = await ReadCashPurchaseProgressAsync(tenant,entity,key,ct);
        var ownerKey = "construction-cash-purchase:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key + "|" + hash))).ToLowerInvariant();
        try
        {
            if (isService)
            {
                var expense = await cashPurchaseExpenses!.CreateConstructionCashPurchaseAsync(tenant, actor,
                    new(entity, normalized.CategoryVersionId!.Value, normalized.MerchantName, normalized.ExpenseDate, normalized.Amount,
                        normalized.CurrencyCode, normalized.PaymentSource, normalized.ProjectId, normalized.BusinessPurpose, ownerKey + ":expense"), ct);
                var link = await LinkExpenseAsync(tenant,entity,siteId,expense.ExpenseId,actor,membership,ownerKey + ":site-link",true,ct);
                await PersistCashPurchaseAsync(tenant,entity,key,"owner_expense_id=$4,state='OwnerCreated',failure_code=null",ct,expense.ExpenseId);
                var finalized = await cashPurchaseExpenses.FinalizeConstructionCashPurchaseAsync(tenant,entity,expense.ExpenseId,expense.Version,ct);
                // Expense posting records the expense; it does not prove that a supplier or
                // employee obligation was settled. Only an owner settlement state may say Paid.
                var state = finalized.AccountingState == "Posted" && finalized.ExpenseState == "Finalized"
                    ? "Finalized" : finalized.ApprovalState == "Pending" ? "PendingApproval" : "NeedsAttention";
                await PersistCashPurchaseAsync(tenant,entity,key,"state=$5,failure_code=$6",ct,expense.ExpenseId,state,
                    state == "Finalized" ? null : "expenses_finalize_pending");
                return new(key,state,expense.ExpenseId,finalized.ExpenseState,link.Id,finalized.Amount,finalized.CurrencyCode,
                    state == "NeedsAttention" ? "expenses_finalize_pending" : null);
            }

            if (normalized.PurchaseOrderId is null)
                return await CompleteDirectGoodsPurchaseAsync(tenant,entity,siteId,actor,membership,normalized,key,ownerKey,progress,ct);

            var order = await purchaseWorkflow!.GetPurchaseOrderAsync(tenant,entity,normalized.PurchaseOrderId.Value,ct)
                ?? throw new ConstructionException("construction.purchase_order_not_found");
            var resumableCompletedOrder = order.State == "Completed" && progress.PurchaseOrderId == order.Id;
            if(order.LegalEntityId!=entity || order.ProjectId!=site.ProjectId
                || (order.State is not ("Approved" or "Sent" or "Open" or "PartiallyCompleted") && !resumableCompletedOrder))
                throw new ConstructionException("construction.purchase_order_scope_invalid");
            var selected=normalized.ReceiptLines!;
            if(selected.Select(line=>line.PurchaseOrderLineId).Distinct().Count()!=selected.Count || selected.Any(line=>line.Quantity<=0 || line.WarehouseId==Guid.Empty))
                throw new ConstructionException("construction.cash_purchase_receipt_invalid");
            var sourceLines=order.Lines.ToDictionary(line=>line.Id);
            foreach(var line in selected)
                if(!sourceLines.TryGetValue(line.PurchaseOrderLineId,out var source) || source.ProductVariantId is null || source.UnitOfMeasureId is null
                    || (progress.ReceiptIds.Length==0 && source.ReceivedQuantity+line.Quantity>source.OrderedQuantity))
                    throw new ConstructionException("construction.cash_purchase_receipt_source_mismatch");
            await LinkOwnerSourceAsync(tenant,entity,siteId,"purchasing","purchase-order",order.Id,actor,membership,ownerKey+":po-link",ct);
            var receipt=progress.ReceiptIds.Length>0 ? new Shared.Contracts.Purchasing.ConstructionReceiptResult(order.Id,progress.ReceiptIds,
                order.Version,order.ReceiptState) : await purchaseWorkflow.ReceiveAsync(tenant,actor,entity,new(entity,order.Id,
                progress.PurchaseOrderVersion??order.Version,ownerKey+":receipt",normalized.ExpenseDate,normalized.ExpenseDate,selected.Select(line=>new Shared.Contracts.Purchasing.ConstructionReceiptLine(
                    line.PurchaseOrderLineId,sourceLines[line.PurchaseOrderLineId].ProductVariantId!.Value,line.WarehouseId,
                    line.LocationId,sourceLines[line.PurchaseOrderLineId].UnitOfMeasureId!.Value,line.Quantity)).ToArray()),Guid.CreateVersion7(),ct);
            if(progress.ReceiptIds.Length==0) await PersistCashPurchaseAsync(tenant,entity,key,"purchase_order_id=$4,receipt_ids=$5,state='Received',failure_code=null",ct,order.Id,receipt.ReceiptIds.ToArray());
            foreach(var receiptId in receipt.ReceiptIds)
                await LinkOwnerSourceAsync(tenant,entity,siteId,"inventory","inventory-operation",receiptId,actor,membership,ownerKey+":receipt-link:"+receiptId.ToString("N"),ct);
            Guid invoiceId;
            if(progress.SupplierInvoiceId is { } storedInvoiceId) invoiceId=storedInvoiceId;
            else if(normalized.SupplierInvoiceId is { } existingInvoiceId)
            {
                var linked=await purchaseSources!.FindLinkedInvoiceAsync(tenant,entity,existingInvoiceId,ct);
                if(linked is null || linked.PurchaseOrderId!=order.Id || linked.ProjectId!=site.ProjectId || linked.SupplierPartyId!=order.SupplierPartyId)
                    throw new ConstructionException("construction.supplier_invoice_scope_invalid");
                invoiceId=existingInvoiceId;
            }
            else
            {
                var refreshed=await purchaseWorkflow.GetPurchaseOrderAsync(tenant,entity,order.Id,ct) ?? throw new ConstructionException("construction.purchase_order_not_found");
                invoiceId=await purchaseWorkflow.CreateSupplierInvoiceAsync(tenant,actor,membership,entity,new(entity,order.Id,refreshed.Version,
                    ownerKey+":supplier-invoice",normalized.ExpenseDate,normalized.SupplierInvoiceNumber!,selected.Select(line=>(line.PurchaseOrderLineId,line.Quantity)).ToArray()),Guid.CreateVersion7(),ct);
            }
            if(progress.SupplierInvoiceId is null) await PersistCashPurchaseAsync(tenant,entity,key,"supplier_invoice_id=$4,invoice_state='Draft',state='InvoiceDraft',failure_code=null",ct,invoiceId);
            await LinkOwnerSourceAsync(tenant,entity,siteId,"purchasing","supplier-invoice",invoiceId,actor,membership,ownerKey+":invoice-link",ct);
            var invoice=await supplierInvoiceWorkflow!.GetAsync(tenant,entity,invoiceId,ct) ?? throw new ConstructionException("construction.supplier_invoice_not_found");
            if(invoice.LegalEntityId!=entity || invoice.Direction!="Payable" || invoice.PartyId!=order.SupplierPartyId || invoice.Lifecycle is not ("Draft" or "Finalized") || invoice.SupplierInvoiceNumber!=normalized.SupplierInvoiceNumber)
                throw new ConstructionException("construction.supplier_invoice_scope_invalid");
            IReadOnlyList<Guid> payableOpenItemIds = progress.PayableOpenItemIds;
            if (invoice.Lifecycle=="Draft")
            {
                var finalizedInvoice = await supplierInvoiceWorkflow.FinalizeAsync(tenant,actor,membership,entity,invoiceId,invoice.Version,
                    ownerKey+":invoice-finalize",Guid.CreateVersion7(),ct);
                payableOpenItemIds = finalizedInvoice.OpenItemIds;
            }
            await PersistCashPurchaseAsync(tenant,entity,key,"invoice_state='Finalized',payable_open_item_ids=$5,state='PendingPayment',failure_code=null",ct,invoiceId,payableOpenItemIds.ToArray());
            Shared.Contracts.Payments.ConstructionSupplierPaymentResult payment;
            if (normalized.ExistingPaymentId is { } existingPaymentId)
            {
                var ownerPayment = await completedPayments!.FindCompletedPaymentAsync(tenant, entity, existingPaymentId, ct);
                var applications = await subledgerInvoices!.ReadSupplierBillApplicationsAsync(tenant, entity, invoiceId, ct);
                var application = applications.SingleOrDefault(item => item.PaymentId == existingPaymentId);
                if (ownerPayment is null || ownerPayment.PartyId != order.SupplierPartyId || ownerPayment.Direction != "Outgoing"
                    || !string.Equals(ownerPayment.CurrencyCode, normalized.CurrencyCode, StringComparison.OrdinalIgnoreCase)
                    || application is null || application.AppliedAmount != ownerPayment.Amount)
                    throw new ConstructionException("construction.completed_payment_scope_invalid");
                payment = new(existingPaymentId, "Completed", invoiceId, "Applied", ownerPayment.Amount, ownerPayment.CurrencyCode);
            }
            else
                payment=await supplierPayments!.PayInvoiceAsync(tenant,actor,membership,Guid.CreateVersion7(),new(entity,null,order.SupplierPartyId,
                    invoiceId,normalized.PaymentAccountId!.Value,normalized.PaymentMethod!,normalized.Amount,normalized.CurrencyCode,
                    normalized.PaymentDate!.Value,normalized.PaymentDate.Value,normalized.SupplierInvoiceNumber!,ownerKey+":supplier-payment",payableOpenItemIds),ct);
            var refreshedBills = await subledgerInvoices!.ReadSupplierBillsAsync(tenant, entity, [invoiceId], ct);
            var refreshedBill = refreshedBills.SingleOrDefault(item => item.InvoiceId == invoiceId);
            var finalState=payment.PaymentState=="Completed" && refreshedBill?.OpenAmount==0m?"Paid":"PendingPayment";
            await PersistCashPurchaseAsync(tenant,entity,key,"payment_id=$4,payment_state=$5,payment_application_state=$6,state=$7,failure_code=null",ct,
                payment.PaymentId,payment.PaymentState,payment.ApplicationState,finalState);
            return new(key,finalState,null,null,null,payment.Amount,payment.CurrencyCode,null,order.Id,receipt.ReceiptIds,invoiceId,
                "Finalized",payment.PaymentId,payment.PaymentState,payment.ApplicationState,
                "Created", normalized.SupplierInvoiceId is null ? "Created" : "Reused", normalized.ExistingPaymentId is null ? "Created" : "Reused");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            var failureCode = exception switch
            {
                ConstructionException constructionFailure => constructionFailure.Code,
                _ => exception.GetType().GetProperty("Code")?.GetValue(exception) as string ?? "construction.owner_operation_pending"
            };
            await store.InScopeAsync(tenant,entity,true,async(c,t) =>
            {
                await ExecuteAsync(c,t,"update business_construction.construction_site_cash_purchase set state='NeedsAttention',failure_code=$4,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and request_key=$3",ct,tenant.Value,entity,key,failureCode);
                return true;
            },ct);
            var failedProgress=await ReadCashPurchaseProgressAsync(tenant,entity,key,ct);
            return new(key,"NeedsAttention",failedProgress.ExpenseId,"NeedsAttention",null,normalized.Amount,normalized.CurrencyCode,
                failureCode,normalized.PurchaseOrderId,failedProgress.ReceiptIds,failedProgress.SupplierInvoiceId,
                failedProgress.InvoiceState,failedProgress.PaymentId,failedProgress.PaymentState);
        }
    }

    private Task<bool> PersistCashPurchaseAsync(TenantId tenant, Guid entity, string key, string assignments, CancellationToken ct, params object?[] values) =>
        store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            var parameters=new object?[]{tenant.Value,entity,key}.Concat(values).ToArray();
            await ExecuteAsync(c,t,$"update business_construction.construction_site_cash_purchase set {assignments},updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and request_key=$3",ct,parameters);
            return true;
        },ct);

    private async Task<ConstructionCashPurchaseResult> CompleteDirectGoodsPurchaseAsync(TenantId tenant, Guid entity, Guid siteId,
        Guid actor, Guid membership, ConstructionCashPurchaseRequest request, string key, string ownerKey,
        CashPurchaseProgress progress, CancellationToken ct)
    {
        var lines = request.DirectGoodsLines!;
        if (request.SupplierPartyId is null || lines.Any(line => line.ProductVariantId == Guid.Empty || line.UnitOfMeasureId == Guid.Empty
                || line.Quantity <= 0 || line.WarehouseId == Guid.Empty || line.UnitCost < 0
                || !string.Equals(line.CurrencyCode, request.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            || lines.Sum(line => line.Quantity * line.UnitCost) <= 0)
            throw new ConstructionException("construction.cash_purchase_direct_goods_invalid");
        if (lines.Select(line => (line.ProductVariantId, line.WarehouseId, line.LocationId, line.UnitOfMeasureId)).Distinct().Count() != lines.Count)
            throw new ConstructionException("construction.cash_purchase_direct_goods_invalid");

        var receiptIds = progress.ReceiptIds;
        if (receiptIds.Length == 0 && request.ExistingReceiptIds is { Count: > 0 })
        {
            var existing = new List<Shared.Contracts.Inventory.InventoryOperationSnapshot>();
            foreach (var id in request.ExistingReceiptIds.Distinct())
            {
                var snapshot = await inventorySources!.GetOperationSnapshotAsync(tenant.Value, entity, id, ct);
                if (snapshot is null || snapshot.LegalEntityId != entity || snapshot.ProjectId != request.ProjectId
                    || snapshot.Status != "Confirmed" || snapshot.IsReversal || snapshot.OperationType != "Receipt"
                    || snapshot.CurrencyCode is not null && !string.Equals(snapshot.CurrencyCode, request.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                    throw new ConstructionException("construction.inventory_receipt_scope_invalid");
                if (snapshot.SourceModule != "purchasing" || snapshot.SourceDocumentId is not { } purchaseOrderId
                    || purchaseWorkflow is null)
                    throw new ConstructionException("construction.inventory_receipt_supplier_unverified");
                var sourceOrder = await purchaseWorkflow.GetPurchaseOrderAsync(tenant, entity, purchaseOrderId, ct);
                if (sourceOrder is null || sourceOrder.LegalEntityId != entity || sourceOrder.ProjectId != request.ProjectId
                    || sourceOrder.SupplierPartyId != request.SupplierPartyId)
                    throw new ConstructionException("construction.inventory_receipt_supplier_unverified");
                existing.Add(snapshot);
            }
            if (existing.Count != lines.Count || existing.Any(item => !lines.Any(line => line.ProductVariantId == item.ProductVariantId
                    && line.WarehouseId == item.WarehouseId && line.UnitOfMeasureId == item.EnteredUomId
                    && line.Quantity * (item.ConversionFactorSnapshot ?? 0m) == item.BaseQuantity)))
                throw new ConstructionException("construction.inventory_receipt_content_mismatch");
            receiptIds = existing.Select(item => item.OperationId).ToArray();
            await PersistCashPurchaseAsync(tenant, entity, key, "receipt_ids=$4,state='Received',failure_code=null", ct, receiptIds);
        }
        else if (receiptIds.Length == 0)
        {
            var sourceId = StableOwnerSourceId(tenant, entity, siteId, key);
            var created = new List<Guid>(lines.Count);
            for (var index = 0; index < lines.Count; index++)
            {
                var line = lines[index];
                created.Add(await inventorySources!.ReceiveAsync(tenant.Value, actor,
                    new Shared.Contracts.Inventory.InventoryMovementRequest(line.ProductVariantId, entity, line.WarehouseId,
                        line.LocationId, line.Quantity, line.UnitOfMeasureId, null, "construction", sourceId,
                        ownerKey + ":receipt:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        request.ExpenseDate, request.ExpenseDate, UnitCost: line.UnitCost, CurrencyCode: request.CurrencyCode,
                        ProjectId: request.ProjectId, SupplierPartyId: request.SupplierPartyId), ct));
            }
            receiptIds = created.ToArray();
            await PersistCashPurchaseAsync(tenant, entity, key, "receipt_ids=$4,state='Received',failure_code=null", ct, receiptIds);
        }
        foreach (var receiptId in receiptIds)
            await LinkOwnerSourceAsync(tenant, entity, siteId, "inventory", "inventory-operation", receiptId, actor, membership,
                ownerKey + ":receipt-link:" + receiptId.ToString("N"), ct);

        var invoiceId = progress.SupplierInvoiceId;
        if (invoiceId is null && request.SupplierInvoiceId is { } existingInvoiceId) invoiceId = existingInvoiceId;
        if (invoiceId is null)
        {
            var sourceId = StableOwnerSourceId(tenant, entity, siteId, key);
            var requestLines = lines.Select(line => new Shared.Contracts.Invoicing.InvoiceSourceLineContract(line.ProductVariantId,
                line.UnitOfMeasureId, null, "Construction site goods", line.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                line.UnitCost.ToString(System.Globalization.CultureInfo.InvariantCulture), SourceLineReference: line.ProductVariantId.ToString("D"))).ToArray();
            invoiceId = await invoiceSources!.CreateDraftFromSourceAsync(tenant, actor, membership,
                new Shared.Contracts.Invoicing.InvoiceSourceDocumentContract("direct", sourceId, "ConstructionSiteSupplierInvoice",
                    ownerKey + ":supplier-invoice", "Payable", entity, null, request.SupplierPartyId!.Value, null, request.ExpenseDate,
                    request.ExpenseDate, request.ExpenseDate, null, request.CurrencyCode, "Exclusive", null,
                    request.SupplierInvoiceNumber!.Trim(), null, requestLines, CreationProvenance: "DirectApi"),
                Guid.CreateVersion7(), ct);
        }
        var invoice = await supplierInvoiceWorkflow!.GetAsync(tenant, entity, invoiceId.Value, ct)
            ?? throw new ConstructionException("construction.supplier_invoice_not_found");
        if (invoice.LegalEntityId != entity || invoice.PartyId != request.SupplierPartyId || invoice.Direction != "Payable"
            || !string.Equals(invoice.CurrencyCode, request.CurrencyCode, StringComparison.OrdinalIgnoreCase)
            || invoice.Lifecycle is not ("Draft" or "Finalized")
            || !string.IsNullOrWhiteSpace(request.SupplierInvoiceNumber) && invoice.SupplierInvoiceNumber != request.SupplierInvoiceNumber.Trim())
            throw new ConstructionException("construction.supplier_invoice_scope_invalid");
        if (progress.SupplierInvoiceId is null)
            await PersistCashPurchaseAsync(tenant, entity, key, "supplier_invoice_id=$4,invoice_state='Draft',state='InvoiceDraft',failure_code=null", ct, invoiceId.Value);
        if (invoice.Lifecycle == "Draft")
            await supplierInvoiceWorkflow.FinalizeAsync(tenant, actor, membership, entity, invoiceId.Value, invoice.Version,
                ownerKey + ":invoice-finalize", Guid.CreateVersion7(), ct);
        var compliance = await invoiceSnapshots!.GetInvoiceComplianceSnapshotAsync(tenant, entity, invoiceId.Value, ct)
            ?? throw new ConstructionException("construction.supplier_invoice_not_found");
        if (!decimal.TryParse(compliance.GrossAmount, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var invoiceAmount) || invoiceAmount != request.Amount
            || compliance.LegalEntityId != entity || compliance.Direction != "Payable" || compliance.CurrencyCode != request.CurrencyCode)
            throw new ConstructionException("construction.supplier_invoice_amount_mismatch");
        await PersistCashPurchaseAsync(tenant, entity, key, "invoice_state='Finalized',state='InvoiceDraft',failure_code=null", ct);

        var bills = await subledgerInvoices!.ReadSupplierBillsAsync(tenant, entity, [invoiceId.Value], ct);
        var bill = bills.SingleOrDefault(item => item.InvoiceId == invoiceId.Value);
        if (bill is null || bill.InvoicedAmount != request.Amount || bill.CurrencyCode != request.CurrencyCode)
            throw new ConstructionException("construction.supplier_invoice_subledger_unavailable");
        Shared.Contracts.Payments.ConstructionSupplierPaymentResult payment;
        if (request.ExistingPaymentId is { } existingPaymentId)
        {
            var ownerPayment = await completedPayments!.FindCompletedPaymentAsync(tenant, entity, existingPaymentId, ct);
            var applications = await subledgerInvoices.ReadSupplierBillApplicationsAsync(tenant, entity, invoiceId.Value, ct);
            var application = applications.SingleOrDefault(item => item.PaymentId == existingPaymentId);
            if (ownerPayment is null || ownerPayment.PartyId != request.SupplierPartyId
                || ownerPayment.Direction != "Outgoing"
                || !string.Equals(ownerPayment.CurrencyCode, request.CurrencyCode, StringComparison.OrdinalIgnoreCase)
                || application is null || application.AppliedAmount != ownerPayment.Amount)
                throw new ConstructionException("construction.completed_payment_scope_invalid");
            payment = new(existingPaymentId, "Completed", invoiceId.Value, bill.OpenAmount == 0 ? "Applied" : "PartiallyApplied",
                ownerPayment.Amount, ownerPayment.CurrencyCode);
        }
        else
        {
            var payablePage = await subledger!.ListOpenItemsAsync(tenant,
                new Shared.Contracts.Subledger.OpenItemListQuery(new Shared.Primitives.Identifiers.LegalEntityId(entity),
                    request.SupplierPartyId!.Value, Shared.Contracts.Subledger.SubledgerDirectionContract.Payable, true, 200, null,
                    CurrencyCode: request.CurrencyCode), ct);
            var payableIds = payablePage.Items.Where(item => item.SourceType == "Bill"
                    && item.SourceReference == invoiceId.Value.ToString("D") && item.PartyId == request.SupplierPartyId
                    && item.Direction == Shared.Contracts.Subledger.SubledgerDirectionContract.Payable
                    && string.Equals(item.TransactionCurrency, request.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.Id).ToArray();
            if (bill.OpenAmount > 0m && payableIds.Length == 0)
                throw new ConstructionException("construction.supplier_invoice_subledger_unavailable");
            payment = await supplierPayments!.PayInvoiceAsync(tenant, actor, membership, Guid.CreateVersion7(),
                new(entity, null, request.SupplierPartyId!.Value, invoiceId.Value, request.PaymentAccountId!.Value,
                    request.PaymentMethod!, request.Amount, request.CurrencyCode, request.PaymentDate!.Value,
                    request.PaymentDate.Value, request.SupplierInvoiceNumber ?? invoice.SupplierInvoiceNumber,
                    ownerKey + ":supplier-payment", payableIds), ct);
        }
        var currentBills = await subledgerInvoices.ReadSupplierBillsAsync(tenant, entity, [invoiceId.Value], ct);
        var currentBill = currentBills.SingleOrDefault(item => item.InvoiceId == invoiceId.Value);
        var state = payment.PaymentState == "Completed" && currentBill?.OpenAmount == 0m ? "Paid" : "PendingPayment";
        await PersistCashPurchaseAsync(tenant, entity, key,
            "payment_id=$4,payment_state=$5,payment_application_state=$6,state=$7,failure_code=null", ct,
            payment.PaymentId, payment.PaymentState, payment.ApplicationState, state);
        return new(key, state, null, null, null, payment.Amount, payment.CurrencyCode, null, null, receiptIds,
            invoiceId, "Finalized", payment.PaymentId, payment.PaymentState, payment.ApplicationState,
            request.ExistingReceiptIds is { Count: > 0 } ? "Reused" : "Created",
            request.SupplierInvoiceId is null ? "Created" : "Reused", request.ExistingPaymentId is null ? "Created" : "Reused");
    }

    private static Guid StableOwnerSourceId(TenantId tenant, Guid entity, Guid siteId, string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"construction-cash-purchase|{tenant.Value:D}|{entity:D}|{siteId:D}|{key}"))[..16];
        bytes[7] = (byte)((bytes[7] & 0x0f) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes);
    }

    private sealed record CashPurchaseProgress(Guid? PurchaseOrderId, long? PurchaseOrderVersion, Guid[] ReceiptIds, Guid[] PayableOpenItemIds, Guid? SupplierInvoiceId,
        Guid? PaymentId, Guid? ExpenseId, string? InvoiceState, string? PaymentState, string? PaymentApplicationState);
    private Task<CashPurchaseProgress> ReadCashPurchaseProgressAsync(TenantId tenant, Guid entity, string key, CancellationToken ct) =>
        store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            await using var command=Command(c,t,"select purchase_order_id,purchase_order_version,receipt_ids,payable_open_item_ids,supplier_invoice_id,payment_id,owner_expense_id,invoice_state,payment_state,payment_application_state from business_construction.construction_site_cash_purchase where tenant_id=$1 and legal_entity_id=$2 and request_key=$3",tenant.Value,entity,key);
            await using var reader=await command.ExecuteReaderAsync(ct);
            if(!await reader.ReadAsync(ct)) throw new ConstructionException("construction.cash_purchase_not_found");
            return new CashPurchaseProgress(reader.IsDBNull(0)?null:reader.GetGuid(0),reader.IsDBNull(1)?null:reader.GetInt64(1),reader.GetFieldValue<Guid[]>(2),reader.GetFieldValue<Guid[]>(3),
                reader.IsDBNull(4)?null:reader.GetGuid(4),reader.IsDBNull(5)?null:reader.GetGuid(5),reader.IsDBNull(6)?null:reader.GetGuid(6),
                reader.IsDBNull(7)?null:reader.GetString(7),reader.IsDBNull(8)?null:reader.GetString(8),reader.IsDBNull(9)?null:reader.GetString(9));
        },ct);
    private static DateTimeOffset ReadUtcTimestamp(Npgsql.NpgsqlDataReader reader,int ordinal) =>
        new(DateTime.SpecifyKind(reader.GetDateTime(ordinal),DateTimeKind.Utc));

    private static async Task<ConstructionSiteDto?> ReadAsync(Npgsql.NpgsqlConnection c,Npgsql.NpgsqlTransaction t,TenantId tenant,Guid entity,Guid id,CancellationToken ct)
    {
        await using var cmd=Command(c,t,"""
          select id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at
          from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and id=$3
          """,tenant.Value,entity,id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var site = new ConstructionSiteDto(r.GetGuid(0),r.GetGuid(1),r.GetGuid(2),r.GetString(3),r.GetString(4),r.GetString(5),
            r.GetGuid(6),r.GetGuid(7),r.GetInt64(8),r.GetFieldValue<DateTimeOffset>(9),r.GetFieldValue<DateTimeOffset>(10));
        await r.DisposeAsync();
        await using var handover = Command(c,t,"""
          select v.revision,v.handed_over_on,v.work_scope,v.recipient,v.unresolved_items::text,
                 v.outstanding_contractual_obligations::text,v.evidence_file_refs,v.recorded_at,v.recorded_by,v.correction_reason
          from business_construction.construction_site_handover h
          join business_construction.construction_site_handover_revision v
            on v.tenant_id=h.tenant_id and v.legal_entity_id=h.legal_entity_id and v.site_id=h.site_id and v.revision=h.revision
          where h.tenant_id=$1 and h.legal_entity_id=$2 and h.site_id=$3
          """,tenant.Value,entity,id);
        await using var handoverReader = await handover.ExecuteReaderAsync(ct);
        if (!await handoverReader.ReadAsync(ct)) return site;
        using var unresolvedJson=System.Text.Json.JsonDocument.Parse(handoverReader.GetString(4));
        using var obligationsJson=System.Text.Json.JsonDocument.Parse(handoverReader.GetString(5));
        var details=new ConstructionSiteHandoverDto(handoverReader.GetInt32(0),handoverReader.GetFieldValue<DateOnly>(1),
            handoverReader.GetString(2),handoverReader.GetString(3),unresolvedJson.RootElement.Deserialize<string[]>(ConstructionJson.Options)??[],
            obligationsJson.RootElement.Deserialize<string[]>(ConstructionJson.Options)??[],handoverReader.GetFieldValue<Guid[]>(6),
            handoverReader.GetFieldValue<DateTimeOffset>(7),handoverReader.GetGuid(8),handoverReader.IsDBNull(9)?null:handoverReader.GetString(9));
        return site with { Handover=details };
    }
    public async Task<ConstructionSiteDto?> GetAsync(TenantId tenant,Guid entity,Guid id,Guid actor,Guid membership,CancellationToken ct,
        bool includeCommercialRetention = false, bool includeReceivables = false, bool includePayables = false) =>
        await store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var site=await ReadAsync(c,t,tenant,entity,id,ct);
            if(site is null || await projects.FindAsync(tenant,entity,site.ProjectId,actor,membership,ct) is null) return null;
            if((!includeCommercialRetention && !includeReceivables && !includePayables) || site.Handover is null) return site;
            var retained = new List<ConstructionSiteRetentionSource>();
            if (includeCommercialRetention)
            {
            await using var command = Command(c,t,"""
                with relevant_contracts as (
                  select distinct d.id,d.number
                  from business_construction.construction_document d
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$4 and d.kind='contracts'
                    and d.state in ('Active','Completed','Terminated','Closed')
                    and (d.site_id=$3 or exists(select 1 from business_construction.construction_document certificate
                      where certificate.tenant_id=d.tenant_id and certificate.legal_entity_id=d.legal_entity_id
                        and certificate.contract_id=d.id and certificate.site_id=$3))
                ), certified_site_adjustments as (
                  select d.id certificate_id,d.contract_id,a.kind,trim(r.currency_code) currency_code,sum(a.amount) amount
                  from business_construction.construction_document d
                  join relevant_contracts c on c.id=d.contract_id
                  join business_construction.certificate_adjustment a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                    and a.document_id=d.id and a.revision=d.revision
                  join business_construction.certificate certificate on certificate.tenant_id=d.tenant_id
                    and certificate.legal_entity_id=d.legal_entity_id and certificate.document_id=d.id and certificate.revision=d.revision
                  join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                    and r.document_id=d.contract_id and r.revision=certificate.contract_revision
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.project_id=$4 and d.state='Certified'
                    and d.site_id=$3 and a.kind in ('Retention','RetentionRelease')
                  group by d.id,d.contract_id,a.kind,r.currency_code
                )
                select (array_agg(a.certificate_id order by a.certificate_id) filter(where a.kind='Retention'))[1],a.contract_id,c.number,a.currency_code,
                  sum(a.amount) filter(where a.kind='Retention'),sum(a.amount) filter(where a.kind='RetentionRelease')
                from certified_site_adjustments a join relevant_contracts c on c.id=a.contract_id
                group by a.contract_id,c.number,a.currency_code
                having coalesce(sum(a.amount) filter(where a.kind='Retention'),0)>0
                order by c.number,a.contract_id,a.currency_code
                """,tenant.Value,entity,id,site.ProjectId);
            await using var reader=await command.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct))
            {
                var withheld=reader.IsDBNull(4)?0m:reader.GetDecimal(4);
                var released=reader.IsDBNull(5)?0m:reader.GetDecimal(5);
                retained.Add(new(reader.GetGuid(0),reader.GetGuid(1),reader.GetString(2),reader.GetString(3),withheld,released,Math.Max(0,withheld-released)));
            }
            }
            IReadOnlyList<ConstructionSiteFinancialObligation>? obligations = null;
            string? obligationCoverage = null;
            if (includeReceivables || includePayables)
            {
                if (subledgerInvoices is null) obligationCoverage = "Unavailable";
                else
                {
                    var refs = new List<(Guid CertificateId, Guid ContractId, string Direction, Guid InvoiceId, string Currency, decimal Amount)>();
                    await using (var query = Command(c,t,"""
                        select d.id,d.contract_id,cr.direction,h.owner_id,trim(cr.currency_code),h.amount
                        from business_construction.construction_document d
                        join business_construction.certificate cert on cert.tenant_id=d.tenant_id and cert.legal_entity_id=d.legal_entity_id
                          and cert.document_id=d.id and cert.revision=d.revision
                        join business_construction.contract_revision cr on cr.tenant_id=d.tenant_id and cr.legal_entity_id=d.legal_entity_id
                          and cr.document_id=d.contract_id and cr.revision=cert.contract_revision
                        join business_construction.owner_handoff h on h.tenant_id=d.tenant_id and h.legal_entity_id=d.legal_entity_id
                          and h.document_id=d.id and h.state='Completed'
                        where d.tenant_id=$1 and d.legal_entity_id=$2 and d.site_id=$3 and d.kind='certificates'
                          and d.state in ('Certified','Completed') and cr.direction in ('Customer','Supplier')
                        order by d.id,h.owner_id
                        """,tenant.Value,entity,id))
                    await using (var handoffReader=await query.ExecuteReaderAsync(ct))
                        while(await handoffReader.ReadAsync(ct)) refs.Add((handoffReader.GetGuid(0),handoffReader.GetGuid(1),handoffReader.GetString(2),
                            handoffReader.GetGuid(3),handoffReader.GetString(4),handoffReader.GetDecimal(5)));
                    var rows = new List<ConstructionSiteFinancialObligation>();
                    var complete = true;
                    foreach (var group in refs.GroupBy(item => item.Direction))
                    {
                        if (group.Key == "Customer")
                        {
                            if (!includeReceivables) { complete=false; continue; }
                            var links=group.Select(item=>new Shared.Contracts.Projects.ProjectInvoiceStatementLink(item.InvoiceId,item.Currency,item.Amount)).ToArray();
                            var ownerRows=await subledgerInvoices.ReadAsync(tenant,entity,links,ct);
                            if(ownerRows.MatchedInvoiceCount!=links.Length) complete=false;
                            foreach(var source in ownerRows.Sources??[])
                            {
                                var reference=group.First(item=>item.InvoiceId==source.InvoiceId);
                                rows.Add(new(reference.CertificateId,reference.ContractId,"Customer",source.InvoiceId,source.DisplayNumber,
                                    source.InvoiceDate,source.CurrencyCode,source.InvoicedAmount,source.SettledAmount,source.OpenAmount));
                            }
                        }
                        else
                        {
                            if (!includePayables) { complete=false; continue; }
                            var invoiceIds=group.Select(item=>item.InvoiceId).Distinct().ToArray();
                            var ownerRows=await subledgerInvoices.ReadSupplierBillsAsync(tenant,entity,invoiceIds,ct);
                            if(ownerRows.Count!=invoiceIds.Length) complete=false;
                            foreach(var source in ownerRows)
                            {
                                var reference=group.First(item=>item.InvoiceId==source.InvoiceId);
                                rows.Add(new(reference.CertificateId,reference.ContractId,"Supplier",source.InvoiceId,source.DisplayNumber,
                                    source.InvoiceDate,source.CurrencyCode,source.InvoicedAmount,source.SettledAmount,source.OpenAmount));
                            }
                        }
                    }
                    obligations=rows;
                    obligationCoverage=complete?"Complete":"Partial";
                }
            }
            return site with { Handover=site.Handover with { CommercialRetentionSources=includeCommercialRetention?retained:null,
                FinancialObligations=obligations,FinancialObligationCoverage=obligationCoverage } };
        },ct);

    public async Task<ConstructionSiteExpenseLinkDto> LinkExpenseAsync(TenantId tenant,Guid entity,Guid siteId,Guid expenseId,
        Guid actor,Guid membership,string? rawKey,bool canReadEntity,CancellationToken ct)
    {
        if(expenseSources is null) throw new ConstructionException("construction.expense_source_unavailable");
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        if(site.State is not ("Draft" or "Active")) throw new ConstructionException("construction.site_not_operational");
        var expense=canReadEntity
            ? await expenseSources.FindAsync(tenant,entity,expenseId,ct)
            : await expenseSources.FindForMemberAsync(tenant,membership,entity,expenseId,ct);
        if(expense is null) throw new ConstructionException("construction.expense_not_found");
        if(expense.LegalEntityId!=entity || expense.ProjectId!=site.ProjectId)
            throw new ConstructionException("construction.expense_scope_invalid");
        var key=Key(rawKey);
        var payload=Hash(new {siteId,projectId=site.ProjectId,expenseId,sourceModule="expenses",sourceType="expense"});
        return await store.InScopeAsync<ConstructionSiteExpenseLinkDto>(tenant,entity,true,async(c,t)=>
        {
            await using(var existing=Command(c,t,"""
                select id,site_id,project_id,linked_at from business_construction.construction_site_owner_source_link
                where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_type='expense' and source_id=$3
                """,tenant.Value,entity,expenseId))
            await using(var reader=await existing.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=siteId || reader.GetGuid(2)!=site.ProjectId)
                        throw new ConstructionException("construction.expense_already_linked");
                    return new(reader.GetGuid(0),siteId,site.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                        expense.Amount,expense.CurrencyCode,expense.State,expense.Version,ReadUtcTimestamp(reader,3));
                }
            }
            await using(var replay=Command(c,t,"select id,site_id,project_id,source_id,payload_hash,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var reader=await replay.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=siteId || reader.GetGuid(2)!=site.ProjectId || reader.GetGuid(3)!=expenseId || reader.GetString(4)!=payload)
                        throw new ConstructionException("construction.idempotency_conflict");
                    return new(reader.GetGuid(0),siteId,site.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                        expense.Amount,expense.CurrencyCode,expense.State,expense.Version,ReadUtcTimestamp(reader,5));
                }
            }
            var linkId=Guid.CreateVersion7();
            await ExecuteAsync(c,t,"""
                insert into business_construction.construction_site_owner_source_link
                (tenant_id,id,legal_entity_id,site_id,project_id,source_module,source_type,source_id,idempotency_key,payload_hash,linked_by,contract_id)
                values($1,$2,$3,$4,$5,'expenses','expense',$6,$7,$8,$9)
                """,ct,tenant.Value,linkId,entity,siteId,site.ProjectId,expenseId,key,payload,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_expense_linked","construction_site",siteId,null,System.Text.Json.JsonSerializer.Serialize(new {expenseId,projectId=site.ProjectId}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            await using var linked=Command(c,t,"select linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and id=$3",tenant.Value,entity,linkId);
            var linkedValue=await linked.ExecuteScalarAsync(ct);
            var linkedAt=linkedValue is DateTime timestamp
                ? new DateTimeOffset(DateTime.SpecifyKind(timestamp,DateTimeKind.Utc)) : DateTimeOffset.UtcNow;
            return new(linkId,siteId,site.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                expense.Amount,expense.CurrencyCode,expense.State,expense.Version,linkedAt);
        },ct);
    }

    public async Task<IReadOnlyList<ConstructionSiteExpenseLinkDto>> ListExpenseLinksAsync(TenantId tenant,Guid entity,Guid siteId,
        Guid actor,Guid membership,bool canReadEntity,CancellationToken ct)
    {
        if(expenseSources is null) return [];
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        var references=await store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var result=new List<(Guid Id,Guid ProjectId,Guid ExpenseId,DateTimeOffset LinkedAt)>();
            await using var command=Command(c,t,"select id,project_id,source_id,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and source_module='expenses' and source_type='expense' order by linked_at desc,id limit 100",tenant.Value,entity,siteId);
            await using var reader=await command.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct)) result.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),ReadUtcTimestamp(reader,3)));
            return result;
        },ct);
        var links=new List<ConstructionSiteExpenseLinkDto>();
        foreach(var reference in references)
        {
            var expense=canReadEntity
                ? await expenseSources.FindAsync(tenant,entity,reference.ExpenseId,ct)
                : await expenseSources.FindForMemberAsync(tenant,membership,entity,reference.ExpenseId,ct);
            if(expense is null || expense.LegalEntityId!=entity) continue;
            links.Add(new(reference.Id,siteId,reference.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                expense.Amount,expense.CurrencyCode,expense.State,expense.Version,reference.LinkedAt,expense.ProjectId,
                expense.ProjectId==reference.ProjectId ? "Current" : expense.ProjectId.HasValue ? "ProjectChanged" : "ProjectRemoved"));
        }
        return links;
    }

    public async Task<ConstructionSiteExpenseLinkDto> CorrectExpenseLinkAsync(TenantId tenant,Guid entity,Guid originSiteId,
        Guid targetSiteId,Guid expenseId,Guid actor,Guid membership,string? rawKey,string? reason,bool canReadEntity,CancellationToken ct)
    {
        if(expenseSources is null) throw new ConstructionException("construction.expense_source_unavailable");
        if(string.IsNullOrWhiteSpace(reason) || reason.Trim().Length<5) throw new ConstructionException("construction.expense_correction_reason_required");
        var origin=await GetAsync(tenant,entity,originSiteId,actor,membership,ct);
        var target=await GetAsync(tenant,entity,targetSiteId,actor,membership,ct);
        if(origin is null || target is null) throw new ConstructionException("construction.site_not_found");
        if(target.State is not ("Draft" or "Active")) throw new ConstructionException("construction.site_not_operational");
        var expense=canReadEntity ? await expenseSources.FindAsync(tenant,entity,expenseId,ct)
            : await expenseSources.FindForMemberAsync(tenant,membership,entity,expenseId,ct);
        if(expense is null) throw new ConstructionException("construction.expense_not_found");
        if(expense.LegalEntityId!=entity || expense.ProjectId!=target.ProjectId)
            throw new ConstructionException("construction.expense_scope_invalid");
        var key=Key(rawKey);
        var payload=Hash(new {originSiteId,targetSiteId,projectId=target.ProjectId,expenseId,reason=reason.Trim()});
        return await store.InScopeAsync<ConstructionSiteExpenseLinkDto>(tenant,entity,true,async(c,t)=>
        {
            await using(var replay=Command(c,t,"select id,site_id,project_id,source_id,payload_hash,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var reader=await replay.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=targetSiteId || reader.GetGuid(2)!=target.ProjectId || reader.GetGuid(3)!=expenseId || reader.GetString(4)!=payload)
                        throw new ConstructionException("construction.idempotency_conflict");
                    return new(reader.GetGuid(0),targetSiteId,target.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                        expense.Amount,expense.CurrencyCode,expense.State,expense.Version,ReadUtcTimestamp(reader,5),expense.ProjectId,"Current");
                }
            }
            Guid linkId; Guid currentSiteId; Guid currentProjectId; DateTimeOffset linkedAt;
            await using(var current=Command(c,t,"select id,site_id,project_id,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_type='expense' and source_id=$3 for update",tenant.Value,entity,expenseId))
            await using(var reader=await current.ExecuteReaderAsync(ct))
            {
                if(!await reader.ReadAsync(ct)) throw new ConstructionException("construction.expense_link_not_found");
                linkId=reader.GetGuid(0); currentSiteId=reader.GetGuid(1); currentProjectId=reader.GetGuid(2); linkedAt=ReadUtcTimestamp(reader,3);
            }
            if(currentSiteId!=originSiteId || (currentSiteId==targetSiteId && currentProjectId==target.ProjectId))
                throw new ConstructionException("construction.expense_correction_scope_invalid");
            await ExecuteAsync(c,t,"update business_construction.construction_site_owner_source_link set site_id=$4,project_id=$5,idempotency_key=$6,payload_hash=$7,linked_by=$8 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,linkId,targetSiteId,target.ProjectId,key,payload,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_expense_link_corrected","construction_site_owner_source_link",linkId,null,
                JsonSerializer.Serialize(new {expenseId,reason=reason.Trim(),fromSiteId=originSiteId,fromProjectId=origin.ProjectId,toSiteId=targetSiteId,toProjectId=target.ProjectId}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            return new(linkId,targetSiteId,target.ProjectId,expense.ExpenseId,expense.MerchantName,expense.ExpenseDate,
                expense.Amount,expense.CurrencyCode,expense.State,expense.Version,linkedAt,expense.ProjectId,"Current");
        },ct);
    }

    public async Task<ConstructionSiteAdvanceLinkDto> LinkAdvanceAsync(TenantId tenant,Guid entity,Guid siteId,Guid advanceId,
        Guid actor,Guid membership,string? rawKey,bool canReadEntity,CancellationToken ct)
    {
        if(expenseSources is null) throw new ConstructionException("construction.advance_source_unavailable");
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        if(site.State is not ("Draft" or "Active")) throw new ConstructionException("construction.site_not_operational");
        var advance=canReadEntity ? await expenseSources.FindAdvanceAsync(tenant,entity,advanceId,ct)
            : await expenseSources.FindAdvanceForMemberAsync(tenant,membership,entity,advanceId,ct);
        if(advance is null) throw new ConstructionException("construction.advance_not_found");
        if(advance.LegalEntityId!=entity) throw new ConstructionException("construction.advance_scope_invalid");
        var key=Key(rawKey);
        var payload=Hash(new {siteId,projectId=site.ProjectId,advanceId,sourceModule="expenses",sourceType="advance"});
        return await store.InScopeAsync<ConstructionSiteAdvanceLinkDto>(tenant,entity,true,async(c,t)=>
        {
            await using(var existing=Command(c,t,"""
                select id,site_id,project_id,linked_at from business_construction.construction_site_owner_source_link
                where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_type='advance' and source_id=$3
                """,tenant.Value,entity,advanceId))
            await using(var reader=await existing.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=siteId || reader.GetGuid(2)!=site.ProjectId) throw new ConstructionException("construction.advance_already_linked");
                    return ToAdvanceLink(reader.GetGuid(0),siteId,site.ProjectId,advance,ReadUtcTimestamp(reader,3));
                }
            }
            await using(var replay=Command(c,t,"select id,site_id,project_id,source_id,payload_hash,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var reader=await replay.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=siteId || reader.GetGuid(2)!=site.ProjectId || reader.GetGuid(3)!=advanceId || reader.GetString(4)!=payload)
                        throw new ConstructionException("construction.idempotency_conflict");
                    return ToAdvanceLink(reader.GetGuid(0),siteId,site.ProjectId,advance,ReadUtcTimestamp(reader,5));
                }
            }
            var linkId=Guid.CreateVersion7();
            await ExecuteAsync(c,t,"""
                insert into business_construction.construction_site_owner_source_link
                  (tenant_id,id,legal_entity_id,site_id,project_id,source_module,source_type,source_id,idempotency_key,payload_hash,linked_by)
                values($1,$2,$3,$4,$5,'expenses','advance',$6,$7,$8,$9)
                """,ct,tenant.Value,linkId,entity,siteId,site.ProjectId,advanceId,key,payload,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_advance_linked","construction_site",siteId,null,JsonSerializer.Serialize(new {advanceId,projectId=site.ProjectId}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            await using var linkedRead=Command(c,t,"select linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and id=$3",tenant.Value,entity,linkId);
            var linkedAt=await linkedRead.ExecuteScalarAsync(ct) is DateTime timestamp?new DateTimeOffset(DateTime.SpecifyKind(timestamp,DateTimeKind.Utc)):DateTimeOffset.UtcNow;
            return ToAdvanceLink(linkId,siteId,site.ProjectId,advance,linkedAt);
        },ct);
    }

    public async Task<IReadOnlyList<ConstructionSiteAdvanceLinkDto>> ListAdvanceLinksAsync(TenantId tenant,Guid entity,Guid siteId,
        Guid actor,Guid membership,bool canReadEntity,CancellationToken ct)
    {
        if(expenseSources is null) return [];
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        var references=await store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var result=new List<(Guid Id,Guid ProjectId,Guid AdvanceId,DateTimeOffset LinkedAt)>();
            await using var command=Command(c,t,"select id,project_id,source_id,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and source_module='expenses' and source_type='advance' order by linked_at desc,id limit 100",tenant.Value,entity,siteId);
            await using var reader=await command.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct)) result.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),ReadUtcTimestamp(reader,3)));
            return result;
        },ct);
        var links=new List<ConstructionSiteAdvanceLinkDto>();
        foreach(var reference in references)
        {
            var advance=canReadEntity?await expenseSources.FindAdvanceAsync(tenant,entity,reference.AdvanceId,ct)
                :await expenseSources.FindAdvanceForMemberAsync(tenant,membership,entity,reference.AdvanceId,ct);
            if(advance is null || advance.LegalEntityId!=entity) continue;
            links.Add(ToAdvanceLink(reference.Id,siteId,reference.ProjectId,advance,reference.LinkedAt));
        }
        return links;
    }

    public async Task<ConstructionSiteOwnerSourceLinkDto> LinkOwnerSourceAsync(TenantId tenant,Guid entity,Guid siteId,
        string sourceModule,string sourceType,Guid sourceId,Guid actor,Guid membership,string? rawKey,CancellationToken ct,
        Guid? contractId = null)
    {
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        if(site.State is not ("Draft" or "Active")) throw new ConstructionException("construction.site_not_operational");
        if(contractId is { } scopedContractId)
        {
            var contract=await store.GetAsync(tenant,entity,"contracts",scopedContractId,ct);
            if(contract is null) throw new ConstructionException("construction.contract_not_found");
            if(contract.ProjectId!=site.ProjectId || contract.State is not ("Active" or "Completed" or "Terminated" or "Closed"))
                throw new ConstructionException("construction.owner_source_contract_scope_invalid");
        }
        var module=sourceModule.Trim().ToLowerInvariant();
        var type=sourceType.Trim().ToLowerInvariant();
        string displayName,state;
        if(module=="purchasing" && type=="purchase-order" && purchaseSources is not null)
        {
            var order=await purchaseSources.FindApprovedOrderAsync(tenant,entity,sourceId,ct);
            if(order is null) throw new ConstructionException("construction.purchase_order_not_found");
            if(order.ProjectId!=site.ProjectId) throw new ConstructionException("construction.purchase_order_scope_invalid");
            displayName=$"{(order.Lines.Count > 0 ? order.Lines[0].Description : "Purchase order")} · {order.CurrencyCode}";
            state="Approved";
        }
        else if(module=="purchasing" && type=="supplier-invoice" && purchaseSources is not null)
        {
            var invoice=await purchaseSources.FindLinkedInvoiceAsync(tenant,entity,sourceId,ct);
            if(invoice is null) throw new ConstructionException("construction.supplier_invoice_not_found");
            if(invoice.ProjectId!=site.ProjectId) throw new ConstructionException("construction.supplier_invoice_scope_invalid");
            displayName=$"Supplier invoice {invoice.InvoiceSequence} · {invoice.PurchaseDescription} · {invoice.CurrencyCode}";
            state="Linked";
        }
        else if(module=="expenses" && type=="expense" && expenseSources is not null)
        {
            var expense=await expenseSources.FindAsync(tenant,entity,sourceId,ct);
            if(expense is null) throw new ConstructionException("construction.expense_not_found");
            if(expense.LegalEntityId!=entity || expense.ProjectId!=site.ProjectId || expense.State!="Finalized")
                throw new ConstructionException("construction.expense_scope_invalid");
            displayName=$"{expense.MerchantName} · {expense.Amount:0.####} {expense.CurrencyCode}";
            state=expense.State;
        }
        else if(module=="inventory" && type=="inventory-operation" && inventorySources is not null)
        {
            var operation=await inventorySources.GetOperationSnapshotAsync(tenant.Value,entity,sourceId,ct);
            if(operation is null) throw new ConstructionException("construction.inventory_operation_not_found");
            if(operation.LegalEntityId!=entity || operation.ProjectId is {} operationProject && operationProject!=site.ProjectId ||
                operation.Status!="Confirmed" || operation.IsReversal || operation.ProductVariantId is null)
                throw new ConstructionException("construction.inventory_operation_scope_invalid");
            var product=catalog is null ? null : await catalog.FindVariantAsync(tenant,operation.ProductVariantId.Value,entity,ct);
            displayName=$"{product?.DisplayName ?? "Stock movement"} · {Math.Abs(operation.BaseQuantity):0.########}";
            state=operation.Status;
        }
        else throw new ConstructionException("construction.owner_source_type_invalid");

        var key=Key(rawKey);
        var payload=Hash(new {siteId,projectId=site.ProjectId,sourceModule=module,sourceType=type,sourceId,contractId});
        return await store.InScopeAsync<ConstructionSiteOwnerSourceLinkDto>(tenant,entity,true,async(c,t)=>
        {
            (Guid Id, Guid SiteId, Guid ProjectId, DateTimeOffset LinkedAt, Guid? ContractId)? existingLink=null;
            await using(var existing=Command(c,t,"""
                select id,site_id,project_id,linked_at,contract_id from business_construction.construction_site_owner_source_link
                where tenant_id=$1 and legal_entity_id=$2 and source_module=$3 and source_type=$4 and source_id=$5
                """,tenant.Value,entity,module,type,sourceId))
            await using(var reader=await existing.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                    existingLink=(reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),ReadUtcTimestamp(reader,3),reader.IsDBNull(4)?null:reader.GetGuid(4));
            }
            if(existingLink is { } existingLinkValue)
            {
                if(existingLinkValue.SiteId!=siteId || existingLinkValue.ProjectId!=site.ProjectId)
                    throw new ConstructionException("construction.owner_source_already_linked");
                if(contractId is null || existingLinkValue.ContractId==contractId)
                    return new(existingLinkValue.Id,siteId,site.ProjectId,module,type,sourceId,displayName,state,existingLinkValue.LinkedAt,existingLinkValue.ContractId);
                if(existingLinkValue.ContractId is not null)
                    throw new ConstructionException("construction.owner_source_contract_conflict");
                await using var associate=Command(c,t,"update business_construction.construction_site_owner_source_link set contract_id=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and contract_id is null",tenant.Value,entity,existingLinkValue.Id,contractId.Value);
                if(await associate.ExecuteNonQueryAsync(ct)!=1)
                    throw new ConstructionException("construction.owner_source_contract_conflict");
                var associationAudit=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                    "site_owner_source_contract_associated","construction_site_owner_source_link",existingLinkValue.Id,null,
                    JsonSerializer.Serialize(new {siteId,projectId=site.ProjectId,sourceModule=module,sourceType=type,sourceId,contractId}),null,"api",
                    Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
                if(audit is NpgsqlAuditWriter pgAssociation) await NpgsqlAuditWriter.WriteAsync(c,t,associationAudit,ct);
                else await audit.WriteAsync(associationAudit,ct);
                return new(existingLinkValue.Id,siteId,site.ProjectId,module,type,sourceId,displayName,state,existingLinkValue.LinkedAt,contractId);
            }
            await using(var replay=Command(c,t,"select id,site_id,project_id,source_module,source_type,source_id,payload_hash,linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var reader=await replay.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    if(reader.GetGuid(1)!=siteId || reader.GetGuid(2)!=site.ProjectId || reader.GetString(3)!=module ||
                        reader.GetString(4)!=type || reader.GetGuid(5)!=sourceId || reader.GetString(6)!=payload)
                        throw new ConstructionException("construction.idempotency_conflict");
                    return new(reader.GetGuid(0),siteId,site.ProjectId,module,type,sourceId,displayName,state,ReadUtcTimestamp(reader,7),contractId);
                }
            }
            var linkId=Guid.CreateVersion7();
            await ExecuteAsync(c,t,"""
                insert into business_construction.construction_site_owner_source_link
                  (tenant_id,id,legal_entity_id,site_id,project_id,source_module,source_type,source_id,idempotency_key,payload_hash,linked_by,contract_id)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)
                """,ct,tenant.Value,linkId,entity,siteId,site.ProjectId,module,type,sourceId,key,payload,actor,contractId is null ? DBNull.Value : contractId.Value);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_owner_source_linked","construction_site",siteId,null,JsonSerializer.Serialize(new {sourceModule=module,sourceType=type,sourceId,projectId=site.ProjectId,contractId}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            await using var linked=Command(c,t,"select linked_at from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and id=$3",tenant.Value,entity,linkId);
            var linkedAt=await linked.ExecuteScalarAsync(ct) is DateTime timestamp?new DateTimeOffset(DateTime.SpecifyKind(timestamp,DateTimeKind.Utc)):DateTimeOffset.UtcNow;
            return new(linkId,siteId,site.ProjectId,module,type,sourceId,displayName,state,linkedAt,contractId);
        },ct);
    }

    public async Task<IReadOnlyList<ConstructionSiteOwnerSourceLinkDto>> ListOwnerSourceLinksAsync(TenantId tenant,Guid entity,
        Guid siteId,Guid actor,Guid membership,bool canReadPurchaseOrders,bool canReadInventory,bool canReadSupplierInvoices,
        bool canReadExpenses,bool canReadContracts,CancellationToken ct)
    {
        var site=await GetAsync(tenant,entity,siteId,actor,membership,ct);
        if(site is null) throw new ConstructionException("construction.site_not_found");
        var rows=await store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var result=new List<(Guid Id,string Module,string Type,Guid SourceId,DateTimeOffset LinkedAt,Guid? ContractId)>();
            await using var command=Command(c,t,"select id,source_module,source_type,source_id,linked_at,contract_id from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and source_module in ('expenses','purchasing','inventory') order by linked_at desc,id limit 100",tenant.Value,entity,siteId);
            await using var reader=await command.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct)) result.Add((reader.GetGuid(0),reader.GetString(1),reader.GetString(2),reader.GetGuid(3),ReadUtcTimestamp(reader,4),reader.IsDBNull(5)?null:reader.GetGuid(5)));
            return result;
        },ct);
        var links=new List<ConstructionSiteOwnerSourceLinkDto>();
        foreach(var row in rows)
        {
            if(row.Module=="expenses" && !canReadExpenses ||
                row.Module=="purchasing" && row.Type=="purchase-order" && !canReadPurchaseOrders ||
                row.Module=="purchasing" && row.Type=="supplier-invoice" && !canReadSupplierInvoices ||
                row.Module=="inventory" && !canReadInventory) continue;
            var displayedLink=await LinkDisplayAsync(tenant,entity,siteId,site.ProjectId,row.Id,row.Module,row.Type,row.SourceId,row.LinkedAt,
                canReadContracts?row.ContractId:null,ct);
            if(displayedLink is not null) links.Add(displayedLink);
        }
        return links;
    }

    private async Task<ConstructionSiteOwnerSourceLinkDto?> LinkDisplayAsync(TenantId tenant,Guid entity,Guid siteId,Guid projectId,
        Guid linkId,string module,string type,Guid sourceId,DateTimeOffset linkedAt,Guid? contractId,CancellationToken ct)
    {
        if(module=="expenses" && type=="expense" && expenseSources is not null)
        {
            var expense=await expenseSources.FindAsync(tenant,entity,sourceId,ct);
            if(expense is null) return new(linkId,siteId,projectId,module,type,sourceId,"Expense unavailable","NeedsResolution",linkedAt,contractId);
            if(expense.ProjectId!=projectId) return new(linkId,siteId,projectId,module,type,sourceId,"Expense project changed","ProjectChanged",linkedAt,contractId);
            return new(linkId,siteId,projectId,module,type,sourceId,$"{expense.MerchantName} · {expense.Amount:0.####} {expense.CurrencyCode}",expense.State,linkedAt,contractId);
        }
        if(module=="purchasing" && type=="purchase-order" && purchaseSources is not null)
        {
            var order=await purchaseSources.FindApprovedOrderAsync(tenant,entity,sourceId,ct);
            if(order is null) return new(linkId,siteId,projectId,module,type,sourceId,"Purchase order unavailable","NeedsResolution",linkedAt,contractId);
            if(order.ProjectId!=projectId) return new(linkId,siteId,projectId,module,type,sourceId,"Purchase order project changed","ProjectChanged",linkedAt,contractId);
            return new(linkId,siteId,projectId,module,type,sourceId,
                $"{(order.Lines.Count > 0 ? order.Lines[0].Description : "Purchase order")} · {order.CurrencyCode}","Approved",linkedAt,contractId);
        }
        if(module=="purchasing" && type=="supplier-invoice" && purchaseSources is not null)
        {
            var invoice=await purchaseSources.FindLinkedInvoiceAsync(tenant,entity,sourceId,ct);
            if(invoice is null) return new(linkId,siteId,projectId,module,type,sourceId,"Supplier invoice unavailable","NeedsResolution",linkedAt,contractId);
            if(invoice.ProjectId!=projectId) return new(linkId,siteId,projectId,module,type,sourceId,"Supplier invoice project changed","ProjectChanged",linkedAt,contractId);
            return new(linkId,siteId,projectId,module,type,sourceId,
                $"Supplier invoice {invoice.InvoiceSequence} · {invoice.PurchaseDescription} · {invoice.CurrencyCode}","Linked",linkedAt,contractId);
        }
        if(module=="inventory" && type=="inventory-operation" && inventorySources is not null)
        {
            var operation=await inventorySources.GetOperationSnapshotAsync(tenant.Value,entity,sourceId,ct);
            if(operation is null) return new(linkId,siteId,projectId,module,type,sourceId,"Stock movement unavailable","NeedsResolution",linkedAt,contractId);
            if(operation.Status!="Confirmed" || operation.IsReversal) return new(linkId,siteId,projectId,module,type,sourceId,"Stock movement reversed","Reversed",linkedAt,contractId);
            if(operation.ProjectId is {} operationProject && operationProject!=projectId)
                return new(linkId,siteId,projectId,module,type,sourceId,"Stock movement project changed","ProjectChanged",linkedAt,contractId);
            if(operation.ProductVariantId is null) return new(linkId,siteId,projectId,module,type,sourceId,"Stock movement has no item detail","NeedsResolution",linkedAt,contractId);
            var product=catalog is null?null:await catalog.FindVariantAsync(tenant,operation.ProductVariantId.Value,entity,ct);
            return new(linkId,siteId,projectId,module,type,sourceId,$"{product?.DisplayName ?? "Stock movement"} · {Math.Abs(operation.BaseQuantity):0.########}",operation.Status,linkedAt,contractId);
        }
        return null;
    }

    private static ConstructionSiteAdvanceLinkDto ToAdvanceLink(Guid id,Guid siteId,Guid projectId,
        Shared.Contracts.Expenses.BusinessAdvanceConstructionSourceReference advance,DateTimeOffset linkedAt) =>
        new(id,siteId,projectId,advance.AdvanceId,advance.Purpose,advance.Amount,advance.IssuedAmount,advance.AppliedAmount,
            advance.ReturnedAmount,advance.CurrencyCode,advance.State,advance.Version,advance.IssuancePaymentId,linkedAt);

    public async Task<Shared.Contracts.Platform.SignedPlatformFileDownload?> CreateHandoverDownloadAsync(TenantId tenant,Guid entity,Guid id,
        Guid fileRef,Guid actor,Guid membership,CancellationToken ct)
    {
        var site=await GetAsync(tenant,entity,id,actor,membership,ct);
        if(site?.Handover is null || !site.Handover.EvidenceFileRefs.Contains(fileRef) || files is null) return null;
        return await files.CreateReadyDownloadAsync(tenant,fileRef,"construction","site-handover",id,TimeSpan.FromMinutes(5),ct);
    }
    public Task<ConstructionSiteDto> TransitionAsync(TenantId tenant,Guid entity,Guid id,Guid actor,Guid membership,string action,
        ConstructionActionRequest request,string? rawKey,CancellationToken ct)
    {
        var key=Key(rawKey);
        var hash=Hash(new {action,id,request});
        return store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            var site=await ReadAsync(c,t,tenant,entity,id,ct) ?? throw new ConstructionException("construction.site_not_found");
            if(await projects.FindAsync(tenant,entity,site.ProjectId,actor,membership,ct) is null) throw new ConstructionException("construction.site_not_found");
            await using(var cmd=Command(c,t,"select site_id,payload_hash from business_construction.construction_site_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var r=await cmd.ExecuteReaderAsync(ct))
            {
                if(await r.ReadAsync(ct))
                {
                    if(r.GetGuid(0)!=id || r.GetString(1)!=hash) throw new ConstructionException("construction.idempotency_conflict");
                    return site;
                }
            }
            var correctingHandover=action=="correct-handover";
            if(site.Version!=request.Version || (correctingHandover ? site.State!="Completed" || site.Handover is null : site.State is not ("Draft" or "Active"))) throw new ConstructionException("construction.version_conflict");
            if(action is not ("complete" or "cancel" or "correct-handover")) throw new ConstructionException("construction.action_invalid");
            if(action=="cancel" && string.IsNullOrWhiteSpace(request.Reason)) throw new ConstructionException("construction.reason_required");
            if(correctingHandover && string.IsNullOrWhiteSpace(request.Reason)) throw new ConstructionException("construction.reason_required");
            if(correctingHandover && request.Reason!.Trim().Length>1000) throw new ConstructionException("construction.reason_invalid");
            ConstructionSiteHandoverRequest? handoverRequest=null;
            if(action is "complete" or "correct-handover")
            {
                if(request.Details is null) throw new ConstructionException("construction.handover_required");
                handoverRequest=ConstructionJson.Read<ConstructionSiteHandoverRequest>(request.Details.Value);
                handoverRequest=NormalizeHandover(handoverRequest);
                foreach(var fileRef in handoverRequest.EvidenceFileRefs!)
                    if(files is null || await files.VerifyReadyReferenceAsync(tenant,fileRef,"construction","site-handover",id,ct) is null)
                        throw new ConstructionException("construction.handover_evidence_unverified");
            }
            var open=action=="correct-handover"?false:await ScalarAsync(c,t,"""
              select exists(select 1 from business_construction.construction_document
               where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and
                (kind='work-packages' and state='Active' or $4='cancel' and state not in ('Cancelled','Corrected')))
              """,ct,tenant.Value,entity,id,action);
            if(open is true) throw new ConstructionException("construction.site_has_work_conflict");
            var state=action is "complete" or "correct-handover"?"Completed":"Cancelled";
            var nextVersion=site.Version+1;
            await ExecuteAsync(c,t,"update business_construction.construction_site set state=$4,version=$5,updated_by=$6,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",
                ct,tenant.Value,entity,id,state,nextVersion,actor);
            if(handoverRequest is not null)
            {
                var revision=correctingHandover?site.Handover!.Revision+1:1;
                await ExecuteAsync(c,t,"""
                  insert into business_construction.construction_site_handover_revision
                    (tenant_id,legal_entity_id,site_id,revision,handed_over_on,work_scope,recipient,unresolved_items,
                     outstanding_contractual_obligations,evidence_file_refs,recorded_by,correction_reason)
                  values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9::jsonb,$10,$11,$12)
                  """,ct,tenant.Value,entity,id,revision,handoverRequest.HandedOverOn,handoverRequest.WorkScope,handoverRequest.Recipient,
                    System.Text.Json.JsonSerializer.Serialize(handoverRequest.UnresolvedItems,ConstructionJson.Options),
                    System.Text.Json.JsonSerializer.Serialize(handoverRequest.OutstandingContractualObligations,ConstructionJson.Options),
                    handoverRequest.EvidenceFileRefs!.ToArray(),actor,correctingHandover?request.Reason!.Trim():null);
                if(correctingHandover)
                    await ExecuteAsync(c,t,"update business_construction.construction_site_handover set revision=$4 where tenant_id=$1 and legal_entity_id=$2 and site_id=$3",
                        ct,tenant.Value,entity,id,revision);
                else
                    await ExecuteAsync(c,t,"insert into business_construction.construction_site_handover(tenant_id,legal_entity_id,site_id,revision) values($1,$2,$3,1)",ct,tenant.Value,entity,id);
            }
            var operation=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{key}"))[..16]);
            await ExecuteAsync(c,t,"""
              insert into business_construction.construction_site_operation(tenant_id,id,legal_entity_id,site_id,operation_id,idempotency_key,payload_hash,actor_id)
              values($1,$2,$3,$4,$5,$6,$7,$8)
              """,ct,tenant.Value,Guid.CreateVersion7(),entity,id,operation,key,hash,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_"+action,"construction_site",id,null,System.Text.Json.JsonSerializer.Serialize(new {state,request.Reason,handover=handoverRequest}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            return await ReadAsync(c,t,tenant,entity,id,ct) ?? throw new InvalidOperationException("Site missing");
        },ct);
    }

    private static ConstructionSiteHandoverRequest NormalizeHandover(ConstructionSiteHandoverRequest request)
    {
        var workScope=request.WorkScope?.Trim()??string.Empty;
        var recipient=request.Recipient?.Trim()??string.Empty;
        if(request.HandedOverOn==default || workScope.Length is < 2 or > 2000 || recipient.Length is < 2 or > 200)
            throw new ConstructionException("construction.handover_details_invalid");
        static string[] NormalizeList(IReadOnlyList<string>? source) => (source??[]).Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>x!.Trim()).Where(x=>x.Length>0).Distinct(StringComparer.Ordinal).ToArray();
        var unresolved=NormalizeList(request.UnresolvedItems);
        var obligations=NormalizeList(request.OutstandingContractualObligations);
        if(unresolved.Any(x=>x.Length>500) || obligations.Any(x=>x.Length>500) || unresolved.Length>40 || obligations.Length>40)
            throw new ConstructionException("construction.handover_details_invalid");
        var refs=(request.EvidenceFileRefs??[]).Distinct().ToArray();
        if(refs.Length>10 || refs.Any(x=>x==Guid.Empty)) throw new ConstructionException("construction.handover_details_invalid");
        return request with { WorkScope=workScope,Recipient=recipient,UnresolvedItems=unresolved,OutstandingContractualObligations=obligations,EvidenceFileRefs=refs };
    }
}

public static class ConstructionSiteEndpoints
{
    private static readonly string[] CashPurchaseGoodsPermissions = ["invoicing.supplier_invoice.finalize"];
    private static readonly string[] CashPurchaseServicePermissions = ["expenses.create", "expenses.finalize"];
    private static readonly string[] CashPurchaseGoodsModules = ["purchasing", "inventory", "invoicing", "payments", "subledger"];
    private static readonly string[] CashPurchaseServiceModules = ["expenses"];
    public static WebApplication MapConstructionSiteTransitions(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}/sites")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/{id:guid}",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionSiteTransitions sites,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            var canReadFinance=subject is not null && auth.Authorize(subject,"construction.finance.read",PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId)));
            var financialScope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadSubledger=subject is not null && canReadFinance && auth.Authorize(subject,"subledger.statement.read",financialScope);
            var canReadReceivables=subject is not null && canReadSubledger && auth.Authorize(subject,"invoicing.customer_invoice.read",financialScope);
            var canReadPayables=subject is not null && canReadSubledger && auth.Authorize(subject,"purchasing.po.read",financialScope)
                && auth.Authorize(subject,"invoicing.supplier_invoice.read",financialScope);
            var site=await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct,canReadFinance,canReadReceivables,canReadPayables);
            return site is null ? Results.NotFound() : Results.Ok(site);
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/cash-purchases",async(Guid legalEntityId,Guid id,ConstructionCashPurchaseRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,
            Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouseScopes,IModuleLifecycleEnforcer lifecycle,CancellationToken ct)=>
        {
            var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed) return Results.Forbid();
            if(string.IsNullOrWhiteSpace(request.IdempotencyKey)) return Results.BadRequest(new {code="construction.idempotency_key_required"});
            var subject=await subjects.LoadAsync(access.Tenant,access.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(access.Tenant,new LegalEntityId(legalEntityId));
            if(!auth.Authorize(subject,"construction.finance.manage",scope)) return Results.Forbid();
            IReadOnlyList<string> receiptPermissions = request.ExistingReceiptIds is { Count: > 0 }
                ? ["inventory.history.read"] : ["inventory.receipt.confirm"];
            IReadOnlyList<string> invoicePermissions = request.SupplierInvoiceId is null
                ? ["invoicing.supplier_invoice.create"] : [];
            IReadOnlyList<string> purchaseOrderPermissions = ["purchasing.receipt.request", "purchasing.invoice.create_from_po", "inventory.receipt.confirm"];
            var requiredPermissions=request.PurchaseKind=="Goods"
                ? CashPurchaseGoodsPermissions.Concat(request.PurchaseOrderId is null
                    ? receiptPermissions.Concat(invoicePermissions)
                    : purchaseOrderPermissions)
                    .Concat(request.ExistingPaymentId is null
                        ? ["payments.outgoing.create", "payments.complete_manual", "subledger.application.create"]
                        : ["payments.read", "subledger.statement.read"])
                    .ToArray()
                : CashPurchaseServicePermissions;
            if(requiredPermissions.Any(permission=>!auth.Authorize(subject,permission,scope))) return Results.Forbid();
            if(request.PurchaseKind=="Goods" && request.ExistingReceiptIds is not { Count: > 0 })
            {
                var warehouseIds=(request.PurchaseOrderId is null ? request.DirectGoodsLines?.Select(line=>line.WarehouseId)
                    : request.ReceiptLines?.Select(line=>line.WarehouseId))?.Distinct().ToArray() ?? [];
                foreach(var warehouseId in warehouseIds)
                {
                    var warehouse=await warehouseScopes.GetWarehouseScopeAsync(access.Tenant.Value,legalEntityId,warehouseId,ct);
                    if(warehouse is null || warehouse.LegalEntityId!=legalEntityId) return Results.Forbid();
                    var warehousePermissionScope=warehouse.BranchId is { } branch
                        ? PermissionScope.ForBranch(access.Tenant,new LegalEntityId(legalEntityId),new BranchId(branch)) : scope;
                    if(!auth.Authorize(subject,"inventory.receipt.confirm",warehousePermissionScope)) return Results.Forbid();
                    var valued=request.PurchaseOrderId is null
                        ? request.DirectGoodsLines?.Any(line=>line.WarehouseId==warehouseId && line.UnitCost>0) == true
                        : false;
                    if(valued && !auth.Authorize(subject,"inventory.revaluation.manage",warehousePermissionScope)) return Results.Forbid();
                }
            }
            var modules=request.PurchaseKind=="Goods"
                ? request.PurchaseOrderId is null ? ["inventory", "invoicing", "payments", "subledger"] : CashPurchaseGoodsModules
                : CashPurchaseServiceModules;
            foreach(var module in modules)
            {
                var ownerAccess=await lifecycle.EvaluateAccessAsync(access.Tenant,module,legalEntityId,true,ct);
                if(!ownerAccess.Allowed) return Results.Conflict(new {code="construction.cash_purchase_owner_unavailable",owner=module});
            }
            try
            {
                var result=await sites.CreateCashPurchaseAsync(access.Tenant,legalEntityId,id,access.ActorId,access.MembershipId,request,request.IdempotencyKey,ct);
                return Results.Ok(result);
            }
            catch(ConstructionException e)
            {
                var status=e.Code.Contains("conflict",StringComparison.Ordinal) ? 409 : e.Code.Contains("not_found",StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode:status,title:e.Code,extensions:new Dictionary<string,object?>{{"code",e.Code}});
            }
        }).RequireModuleMutation("construction","construction.finance.manage");
        group.MapGet("/{id:guid}/owner-source-links",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionSiteTransitions sites,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadPurchasing=auth.Authorize(subject,"purchasing.po.read",scope);
            var canReadInventory=auth.Authorize(subject,"inventory.history.read",scope);
            var canReadSupplierInvoices=auth.Authorize(subject,"invoicing.supplier_invoice.read",scope);
            var canReadExpenses=auth.Authorize(subject,"expenses.read",scope) || auth.Authorize(subject,"expenses.audit.read",scope);
            var canReadContracts=auth.Authorize(subject,"construction.contract.read",scope);
            try { return Results.Ok(await sites.ListOwnerSourceLinksAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,canReadPurchasing,canReadInventory,canReadSupplierInvoices,canReadExpenses,canReadContracts,ct)); }
            catch(ConstructionException e) { return Results.NotFound(new {code=e.Code}); }
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/owner-source-links",async(Guid legalEntityId,Guid id,ConstructionSiteOwnerSourceLinkRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var ownerPermission=request.SourceModule=="purchasing" && request.SourceType=="purchase-order" ? "purchasing.po.read" :
                request.SourceModule=="purchasing" && request.SourceType=="supplier-invoice" ? "invoicing.supplier_invoice.read" :
                request.SourceModule=="expenses" && request.SourceType=="expense" ? "expenses.read" :
                request.SourceModule=="inventory" ? "inventory.history.read" : "";
            var ownerAllowed=ownerPermission=="expenses.read"
                ? auth.Authorize(subject,"expenses.read",scope) || auth.Authorize(subject,"expenses.audit.read",scope)
                : ownerPermission.Length>0 && auth.Authorize(subject,ownerPermission,scope);
            if(!ownerAllowed) return Results.Forbid();
            if(request.ContractId is not null && !auth.Authorize(subject,"construction.contract.read",scope)) return Results.Forbid();
            try
            {
                var link=await sites.LinkOwnerSourceAsync(a.Tenant,legalEntityId,id,request.SourceModule,request.SourceType,
                    request.SourceId,a.ActorId,a.MembershipId,request.IdempotencyKey,ct,request.ContractId);
                return Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{id:D}/owner-source-links/{link.Id:D}",link);
            }
            catch(ConstructionException e)
            {
                var status=e.Code.Contains("conflict",StringComparison.Ordinal) || e.Code.Contains("already_linked",StringComparison.Ordinal) || e.Code.Contains("scope_invalid",StringComparison.Ordinal) ? 409
                    : e.Code.EndsWith("not_found",StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode:status,title:e.Code,extensions:new Dictionary<string,object?> { ["code"]=e.Code });
            }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapGet("/{id:guid}/advance-links",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionSiteTransitions sites,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadEntity=auth.Authorize(subject,"expenses.reimbursement.manage",scope) || auth.Authorize(subject,"expenses.approve",scope)
                || auth.Authorize(subject,"expenses.finalize",scope);
            try { return Results.Ok(await sites.ListAdvanceLinksAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,canReadEntity,ct)); }
            catch(ConstructionException e) { return Results.NotFound(new {code=e.Code}); }
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/advance-links",async(Guid legalEntityId,Guid id,ConstructionSiteAdvanceLinkRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadEntity=auth.Authorize(subject,"expenses.reimbursement.manage",scope) || auth.Authorize(subject,"expenses.approve",scope)
                || auth.Authorize(subject,"expenses.finalize",scope);
            try
            {
                var link=await sites.LinkAdvanceAsync(a.Tenant,legalEntityId,id,request.AdvanceId,a.ActorId,a.MembershipId,
                    request.IdempotencyKey,canReadEntity,ct);
                return Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{id:D}/advance-links/{link.Id:D}",link);
            }
            catch(ConstructionException e)
            {
                var status=e.Code.Contains("conflict",StringComparison.Ordinal) || e.Code.Contains("already_linked",StringComparison.Ordinal) ? 409
                    : e.Code.EndsWith("not_found",StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode:status,title:e.Code,extensions:new Dictionary<string,object?> { ["code"]=e.Code });
            }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapGet("/{id:guid}/expense-links",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionSiteTransitions sites,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadEntity=auth.Authorize(subject,"expenses.edit",scope) || auth.Authorize(subject,"expenses.approve",scope)
                || auth.Authorize(subject,"expenses.finalize",scope) || auth.Authorize(subject,"expenses.audit.read",scope);
            try { return Results.Ok(await sites.ListExpenseLinksAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,canReadEntity,ct)); }
            catch(ConstructionException e) { return Results.NotFound(new {code=e.Code}); }
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/expense-links",async(Guid legalEntityId,Guid id,ConstructionSiteExpenseLinkRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadEntity=auth.Authorize(subject,"expenses.edit",scope) || auth.Authorize(subject,"expenses.approve",scope)
                || auth.Authorize(subject,"expenses.finalize",scope) || auth.Authorize(subject,"expenses.audit.read",scope);
            try
            {
                var link=await sites.LinkExpenseAsync(a.Tenant,legalEntityId,id,request.ExpenseId,a.ActorId,a.MembershipId,
                    request.IdempotencyKey,canReadEntity,ct);
                return Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{id:D}/expense-links/{link.Id:D}",link);
            }
            catch(ConstructionException e)
            {
                var status=e.Code.Contains("conflict",StringComparison.Ordinal) || e.Code.Contains("already_linked",StringComparison.Ordinal) ? 409
                    : e.Code.EndsWith("not_found",StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode:status,title:e.Code,extensions:new Dictionary<string,object?> { ["code"]=e.Code });
            }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapPost("/{id:guid}/expense-links/correct",async(Guid legalEntityId,Guid id,CorrectConstructionSiteExpenseLinkRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var subject=await subjects.LoadAsync(a.Tenant,a.MembershipId,ct);
            if(subject is null) return Results.Unauthorized();
            var scope=PermissionScope.ForLegalEntity(a.Tenant,new LegalEntityId(legalEntityId));
            var canReadEntity=auth.Authorize(subject,"expenses.edit",scope) || auth.Authorize(subject,"expenses.approve",scope)
                || auth.Authorize(subject,"expenses.finalize",scope) || auth.Authorize(subject,"expenses.audit.read",scope);
            try
            {
                var link=await sites.CorrectExpenseLinkAsync(a.Tenant,legalEntityId,id,request.TargetSiteId,request.ExpenseId,
                    a.ActorId,a.MembershipId,request.IdempotencyKey,request.Reason,canReadEntity,ct);
                return Results.Ok(link);
            }
            catch(ConstructionException e)
            {
                var status=e.Code.Contains("conflict",StringComparison.Ordinal) || e.Code.Contains("scope_invalid",StringComparison.Ordinal) ? 409
                    : e.Code.EndsWith("not_found",StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode:status,title:e.Code,extensions:new Dictionary<string,object?> { ["code"]=e.Code });
            }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapPost("/{id:guid}/actions/{action}",async(Guid legalEntityId,Guid id,string action,ConstructionActionRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            try { return Results.Ok(await sites.TransitionAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,action,request,
                http.Request.Headers["Idempotency-Key"].FirstOrDefault(),ct)); }
            catch(ConstructionException e) { return Results.Problem(statusCode:e.Code.EndsWith("conflict",StringComparison.Ordinal)?409:
                e.Code.EndsWith("not_found",StringComparison.Ordinal)?404:400,title:e.Code,extensions:new Dictionary<string,object?> {["code"]=e.Code}); }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapPost("/{id:guid}/handover-evidence/upload-intents",async(Guid legalEntityId,Guid id,ConstructionSiteHandoverUploadRequest request,
            HttpContext http,ConstructionSiteTransitions sites,Shared.Contracts.Platform.IPlatformFileUploadCapability files,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var site=await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct);
            if(site is null) return Results.NotFound();
            try
            {
                var intent=await files.CreateUploadIntentAsync(a.Tenant,a.ActorId,a.MembershipId,"construction","site-handover",id,
                    request.FileName,request.ContentType,request.SizeBytes,"internal",ct);
                return intent is null ? Results.Problem(statusCode:503,title:"construction.handover_upload_unavailable") : Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{id:D}/handover-evidence/uploads/{intent.FileRef:D}",intent);
            }
            catch(Shared.Contracts.Platform.PlatformFileStorageUnavailableException) { return Results.Problem(statusCode:503,title:"construction.handover_upload_unavailable"); }
            catch(Core.Services.PlatformFileContentRejectedException) { return Results.BadRequest(new {code="construction.handover_upload_invalid"}); }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapGet("/{id:guid}/handover-evidence/{fileRef:guid}/download",async(Guid legalEntityId,Guid id,Guid fileRef,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var download=await sites.CreateHandoverDownloadAsync(a.Tenant,legalEntityId,id,fileRef,a.ActorId,a.MembershipId,ct);
            return download is null?Results.NotFound():Results.Redirect(download.Url);
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/handover-evidence/uploads/{fileRef:guid}/complete",async(Guid legalEntityId,Guid id,Guid fileRef,
            HttpContext http,ConstructionSiteTransitions sites,Shared.Contracts.Platform.IPlatformFileUploadCapability uploads,
            Shared.Contracts.Platform.IPlatformFileReferenceCapability files,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            if(await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct) is null) return Results.NotFound();
            var result=await uploads.CompleteUploadAsync(a.Tenant,a.ActorId,a.MembershipId,"construction","site-handover",id,fileRef,ct);
            if(result is null || !result.Ready || result.Rejected) return Results.Conflict(new {code=result?.ReasonCode??"construction.handover_evidence_not_ready"});
            var verified=await files.VerifyReadyReferenceAsync(a.Tenant,fileRef,"construction","site-handover",id,ct);
            return verified is null ? Results.Conflict(new {code="construction.handover_evidence_not_ready"}) : Results.Ok(new {fileRef=verified.FileRef,ready=true});
        }).RequireModuleMutation("construction","construction.site.create");
        return app;
    }
}
