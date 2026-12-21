using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.FinanceBase.DTOs;
using Modules.FinanceBase.Entities;
using Modules.FinanceBase.Services;
using Modules.Ledger.DTOs;
using Modules.Ledger.Services;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Services;
using Shared.Contracts.Invoicing;
using Modules.Subledger.Services;
using Npgsql;
using Shared.Contracts.Ledger;
using Shared.Contracts.Subledger;
using Shared.Contracts.Tax;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class Rel1FinancialAcceptanceTests(ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf101");
    private static readonly Guid EntityId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf102");
    private static readonly Guid BranchId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf103");
    private static readonly Guid CustomerId = Guid.Parse("01a2995a-53f9-70d8-8bdb-f500cb2dcce4");
    private static readonly Guid SupplierId = Guid.Parse("01a2995a-5499-7b33-8179-e71f4f8746ad");
    private static readonly Guid BankId = Guid.Parse("01a2995a-5538-74cc-807d-670cb45ec2fb");
    private static readonly Guid CashId = Guid.Parse("01a2995a-55ec-7a7c-9a20-6856e84e5567");
    private static readonly Guid OperatorId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf104");
    private static readonly Guid MembershipId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf106");
    private const string LedgerBatchIdentity = "rel1-r102-opening-v2";
    private const string SubledgerBatchIdentity = "rel1-r102-subledger-opening-v2";
    // The managed setup was created on 2026-12-21 and its posting-rule versions are effective from that date.
    private static readonly DateOnly Cutoff = new(2026, 12, 21);

    [Fact]
    public async Task PostsRepeatSafeOpeningAndReconcilesExactItemsAndTreasuryBooks()
    {
        var runtime = Required("TODIR_DATABASE_CONNECTION");
        var admin = Required("TODIR_P04_ADMIN_CONNECTION");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtime)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Core.Entitlements.DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureTestServices(services =>
            {
                services.RemoveAll<ITaxCapabilities>();
                services.AddSingleton<ITaxCapabilities, Rel1NonStatutoryTaxFixture>();
            }));

        var tenant = new TenantId(TenantId);
        var entity = new LegalEntityId(EntityId);
        var financeBase = factory.Services.GetRequiredService<FinanceBaseService>();
        var enabledCurrencies = await financeBase.ListEntityCurrenciesAsync(tenant, entity, CancellationToken.None);
        if (!enabledCurrencies.Any(item => item.CurrencyCode == "EGP" && item.Enabled))
            await financeBase.EnableCurrencyAsync(tenant, OperatorId, MembershipId, entity, "EGP", new EnableCurrencyRequest(),
                Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf125"), CancellationToken.None);
        var financialPolicy = await financeBase.GetPolicyAsync(tenant, entity, CancellationToken.None);
        if (financialPolicy is null)
        {
            var roundingPolicies = await financeBase.ListRoundingPoliciesAsync(tenant, CancellationToken.None);
            var roundingPolicy = roundingPolicies.FirstOrDefault(policy => policy.Code == "REL1-R102-ROUNDING");
            if (roundingPolicy is null)
                roundingPolicy = await financeBase.CreateRoundingPolicyAsync(tenant,
                    new CreateRoundingPolicyRequest("REL1-R102-ROUNDING", "تقريب قبول REL1", "REL1 acceptance rounding", RoundingMode.HalfUp, 2, "0.01"),
                    Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf126"), CancellationToken.None);
            financialPolicy = await financeBase.UpdatePolicyAsync(tenant, entity,
                new UpdateFinancialPolicyRequest(roundingPolicy.Id, 30, false, 0), Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf127"), CancellationToken.None);
        }
        var ledger = factory.Services.GetRequiredService<LedgerService>();
        var subledger = factory.Services.GetRequiredService<SubledgerService>();
        var payments = factory.Services.GetRequiredService<PaymentsService>();
        var invoicing = factory.Services.GetRequiredService<IPosInvoicingCapabilities>();
        var sourceInvoices = factory.Services.GetRequiredService<IInvoicingSourceCapabilities>();
        var corrections = factory.Services.GetRequiredService<IInvoicingCorrectionCapabilities>();
        var invoiceStates = factory.Services.GetRequiredService<IServiceInvoiceReadCapability>();
        var invoiceSnapshots = factory.Services.GetRequiredService<IInvoiceComplianceSnapshotCapability>();
        var configurationId = await ledger.GetActiveConfigurationVersionIdAsync(tenant, entity);
        var accounts = await ledger.ListAccountsAsync(tenant, entity, CancellationToken.None);
        Guid Account(string code) => accounts.Single(item => item.Code == code).Id;
        var cashAccount = Account("110000");
        var arAccount = Account("120000");
        var apAccount = Account("210000");
        var equityAccount = Account("310000");

        await using var connection = new NpgsqlConnection(admin);
        await connection.OpenAsync();
        var ledgerBatchId = await FindIdAsync(connection,
            "select id from finance_ledger.opening_balance_batch where tenant_id=$1 and legal_entity_id=$2 and batch_identity=$3", TenantId, EntityId, LedgerBatchIdentity);
        if (ledgerBatchId is null)
        {
            ledgerBatchId = await ledger.CreateOpeningBatchAsync(tenant, entity,
                new CreateOpeningBalanceBatchRequest(LedgerBatchIdentity, "sha256:rel1-r102-opening-v2", "REL1-controlled-acceptance", Cutoff,
                [
                    new(arAccount, 1000m, 0m, "EGP", 1000m, 0m, 1m, "REL1-AR", "REL1-OPENING-AR"),
                    new(apAccount, 0m, 650m, "EGP", 0m, 650m, 1m, "REL1-AP", "REL1-OPENING-AP"),
                    new(cashAccount, 300m, 0m, "EGP", 300m, 0m, 1m, "REL1-BANK", BankId.ToString("D")),
                    new(cashAccount, 200m, 0m, "EGP", 200m, 0m, 1m, "REL1-CASH", CashId.ToString("D")),
                    new(equityAccount, 0m, 850m, "EGP", 0m, 850m, 1m, "REL1-EQUITY", "REL1-OPENING-EQUITY")
                ]), OperatorId, CancellationToken.None);
        }
        var opening = await ledger.GetOpeningBatchAsync(tenant, entity, ledgerBatchId.Value);
        Assert.NotNull(opening);
        if (opening!.Status is not ("Posted" or "Locked"))
            await ledger.PostOpeningBatchAsync(tenant, entity, ledgerBatchId.Value, OperatorId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf120"), CancellationToken.None);

        var controlReference = $"configuration:{configurationId:D}";
        var subledgerBatchId = await FindIdAsync(connection,
            "select id from finance_subledger.opening_batch where tenant_id=$1 and legal_entity_id=$2 and batch_identity=$3", TenantId, EntityId, SubledgerBatchIdentity);
        if (subledgerBatchId is null)
        {
            subledgerBatchId = await subledger.CreateOpeningSubledgerBatchAsync(tenant, MembershipId,
                new CreateOpeningSubledgerBatchCommand(entity, SubledgerBatchIdentity, Cutoff, "EGP", controlReference,
                    "rel1-r102-subledger-opening-v2", OperatorId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf121")), CancellationToken.None);
        }
        var openingValidation = await subledger.ValidateOpeningSubledgerBatchAsync(tenant, MembershipId, entity, subledgerBatchId.Value, CancellationToken.None);
        if (openingValidation.LineCount == 0)
        {
            await subledger.AddOpeningSubledgerLinesAsync(tenant, MembershipId, entity, subledgerBatchId.Value,
            [
                new("rel1-open-ar", CustomerId, SubledgerDirectionContract.Receivable, SubledgerPolarityContract.Debit, "REL1-OPENING-AR", Cutoff, Cutoff.AddDays(30), "EGP", "1000", "EGP", "1000", "Receivable", arAccount.ToString("D"), controlReference),
                new("rel1-open-ap", SupplierId, SubledgerDirectionContract.Payable, SubledgerPolarityContract.Credit, "REL1-OPENING-AP", Cutoff, Cutoff.AddDays(30), "EGP", "650", "EGP", "650", "Payable", apAccount.ToString("D"), controlReference)
            ], OperatorId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf122"), CancellationToken.None);
        }
        var subledgerBatch = await subledger.GetOpeningSubledgerBatchAsync(tenant, entity, subledgerBatchId.Value);
        Assert.NotNull(subledgerBatch);
        if (subledgerBatch!.Status != "Finalized")
            await subledger.FinalizeOpeningSubledgerBatchAsync(tenant, MembershipId, entity, subledgerBatchId.Value, OperatorId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf123"), CancellationToken.None);
        var openingItemsResult = await subledger.FinalizeOpeningSubledgerBatchAsync(tenant, MembershipId, entity, subledgerBatchId.Value, OperatorId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf124"), CancellationToken.None);

        var ar = await ledger.GetControlBalanceAsync(tenant, entity, "Receivable", configurationId, Cutoff);
        var ap = await ledger.GetControlBalanceAsync(tenant, entity, "Payable", configurationId, Cutoff);
        var bank = await ledger.GetTreasuryBookBalanceAsync(tenant, entity, BankId, "EGP", Cutoff);
        var cash = await ledger.GetTreasuryBookBalanceAsync(tenant, entity, CashId, "EGP", Cutoff);
        Assert.Equal(configurationId, ar.ConfigurationVersionId);
        Assert.Equal(configurationId, ap.ConfigurationVersionId);
        Assert.Equal("EGP", bank.CurrencyCode);
        Assert.Equal("EGP", cash.CurrencyCode);
        var openingItems = await Task.WhenAll(openingItemsResult.OpenItemIds.Select(id => subledger.GetOpenItemAsync(tenant, entity, id, CancellationToken.None)));
        Assert.Contains(openingItems, item => item is not null && item.Direction == SubledgerDirectionContract.Receivable);
        Assert.Contains(openingItems, item => item is not null && item.Direction == SubledgerDirectionContract.Payable);
        var customerSource = new InvoiceSourceDocumentContract("direct", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf140"), "Rel1CustomerFinancialAcceptance", "rel1-r102-customer-invoice-v1", "Receivable", EntityId, BranchId,
                CustomerId, null, Cutoff, Cutoff, Cutoff, null, "EGP", "Exclusive", null, null, null,
                [new InvoiceSourceLineContract(null, null, "EA", "REL-1 acceptance service", "1", "100", "test-owned controlled financial fixture", SourceLineReference: "REL1-R102-CUSTOMER-LINE")],
                CreationProvenance: "DirectApi");
        var customerInvoice = await CreateOrReadFinalizedInvoiceAsync(sourceInvoices, invoicing, invoiceStates, tenant, connection, customerSource,
            Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf141"));
        var supplierSource = new InvoiceSourceDocumentContract("purchasing", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf142"), "Rel1SupplierFinancialAcceptance", "rel1-r102-supplier-invoice-v1", "Payable", EntityId, BranchId,
                SupplierId, null, Cutoff, Cutoff, Cutoff, null, "EGP", "Exclusive", null, "REL1-R102-SUPPLIER-BILL", null,
                [new InvoiceSourceLineContract(null, null, "EA", "REL-1 acceptance expense", "1", "50", "test-owned controlled financial fixture", SourceLineReference: "REL1-R102-SUPPLIER-LINE")]);
        var supplierInvoice = await CreateOrReadFinalizedInvoiceAsync(sourceInvoices, invoicing, invoiceStates, tenant, connection, supplierSource,
            Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf143"));
        var originalSnapshot = await invoiceSnapshots.GetInvoiceComplianceSnapshotAsync(tenant, EntityId, customerInvoice.InvoiceId, CancellationToken.None);
        Assert.NotNull(originalSnapshot);
        var creditRequest = new InvoiceCreditNoteRequest(customerInvoice.InvoiceId, EntityId, Cutoff, Cutoff, Cutoff, null, "Controlled 50 percent correction acceptance",
            "rel1-r102-customer-credit-note-v1", [new(originalSnapshot!.Lines.Single().LineId, 0.5m)]);
        var correctionId = await corrections.CreateCreditNoteDraftAsync(tenant, OperatorId, MembershipId, creditRequest,
            Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf144"), CancellationToken.None);
        var correctionState = await invoiceStates.GetServiceInvoiceStateAsync(tenant, EntityId, correctionId, CancellationToken.None);
        var correction = correctionState?.Lifecycle == "Finalized"
            ? await ReadFinalizedInvoiceAsync(connection, correctionId)
            : await invoicing.CreateAndFinalizeCreditNoteAsync(tenant, OperatorId, MembershipId, creditRequest,
                Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf144"), CancellationToken.None);
        var originalSnapshotAfterCorrection = await invoiceSnapshots.GetInvoiceComplianceSnapshotAsync(tenant, EntityId, customerInvoice.InvoiceId, CancellationToken.None);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(originalSnapshot), System.Text.Json.JsonSerializer.Serialize(originalSnapshotAfterCorrection));
        var customerOpenItems = await subledger.ListOpenItemsAsync(tenant, new(entity, CustomerId, SubledgerDirectionContract.Receivable, false, 20, null, CurrencyCode: "EGP"), CancellationToken.None);
        var supplierOpenItems = await subledger.ListOpenItemsAsync(tenant, new(entity, SupplierId, SubledgerDirectionContract.Payable, false, 20, null, CurrencyCode: "EGP"), CancellationToken.None);
        var customerInvoiceItemId = customerOpenItems.Items.Single(item => item.SourceDisplayNumber == customerInvoice.DocumentNumber).Id;
        var supplierInvoiceItemId = supplierOpenItems.Items.Single(item => item.SourceDisplayNumber == supplierInvoice.DocumentNumber).Id;
        var receiptDraft = await payments.CreateDraftAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf130"),
            new CreatePaymentRequest(EntityId, BranchId, PaymentType.CustomerReceipt, CustomerId, "100", "EGP", PaymentMethod.BankTransfer, BankId,
                Cutoff, Cutoff, null, "REL1-R102-RECEIPT", null, null, "Rel1Acceptance", "customer-receipt-v1"), "rel1-r102-customer-receipt-v1", CancellationToken.None);
        var receipt = await payments.CompleteManualAsync(tenant, OperatorId, MembershipId, EntityId, receiptDraft.Id,
            "rel1-r102-customer-receipt-v1:complete", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf131"), CancellationToken.None);
        SubledgerApplicationResult? receiptApplication = null;
        var currentCustomerItem = customerOpenItems.Items.Single(item => item.Id == customerInvoiceItemId);
        if (currentCustomerItem.Status != "Settled")
            receiptApplication = await payments.ApplyToPaymentAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf132"),
                EntityId, BranchId, receipt.Id, new ApplyPaymentRequest(Cutoff, Cutoff, [new(customerInvoiceItemId, "100")]), "rel1-r102-customer-receipt-apply-v1", CancellationToken.None);
        var supplierDraft = await payments.CreateDraftAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf133"),
            new CreatePaymentRequest(EntityId, BranchId, PaymentType.SupplierPayment, SupplierId, "50", "EGP", PaymentMethod.BankTransfer, BankId,
                Cutoff, Cutoff, null, "REL1-R102-SUPPLIER-PAYMENT", null, "REL1-R102-SUPPLIER-PAYMENT", "Rel1Acceptance", "supplier-payment-v1"), "rel1-r102-supplier-payment-v1", CancellationToken.None);
        var supplierPayment = await payments.CompleteManualAsync(tenant, OperatorId, MembershipId, EntityId, supplierDraft.Id,
            "rel1-r102-supplier-payment-v1:complete", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf134"), CancellationToken.None);
        SubledgerApplicationResult? supplierApplication = null;
        var currentSupplierItem = supplierOpenItems.Items.Single(item => item.Id == supplierInvoiceItemId);
        if (currentSupplierItem.Status != "Settled")
            supplierApplication = await payments.ApplyToPaymentAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf135"),
                EntityId, BranchId, supplierPayment.Id, new ApplyPaymentRequest(Cutoff, Cutoff, [new(supplierInvoiceItemId, "50")]), "rel1-r102-supplier-payment-apply-v1", CancellationToken.None);
        Assert.True(receiptApplication is null || receiptApplication.ApplicationIds.Count == 1);
        Assert.True(supplierApplication is null || supplierApplication.ApplicationIds.Count == 1);
        var reversalDraft = await payments.CreateDraftAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf150"),
            new CreatePaymentRequest(EntityId, BranchId, PaymentType.SupplierPayment, SupplierId, "10", "EGP", PaymentMethod.BankTransfer, BankId,
                Cutoff, Cutoff, null, "REL1-R102-REVERSAL", null, "REL1-R102-REVERSAL", "Rel1Acceptance", "supplier-reversal-v1"), "rel1-r102-supplier-reversal-v1", CancellationToken.None);
        var reversalCompleted = reversalDraft.State == PaymentBusinessState.Draft
            ? await payments.CompleteManualAsync(tenant, OperatorId, MembershipId, EntityId, reversalDraft.Id, "rel1-r102-supplier-reversal-v1:complete",
                Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf151"), CancellationToken.None)
            : reversalDraft;
        PaymentRecord reversal;
        if (reversalCompleted.State == PaymentBusinessState.Reversed)
        {
            var reversalPaymentId = await FindIdAsync(connection,
                "select id from finance_payments.payment where tenant_id=$1 and legal_entity_id=$2 and source_type='PaymentReversal' and source_reference=$3",
                TenantId, EntityId, reversalDraft.Id.ToString("D"));
            Assert.NotNull(reversalPaymentId);
            reversal = (await payments.GetAsync(tenant, EntityId, BranchId, reversalPaymentId!.Value, CancellationToken.None))!;
        }
        else
            reversal = await payments.ReverseAsync(tenant, OperatorId, MembershipId, Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf152"),
                new ReversePaymentRequest(Cutoff, Cutoff, "rel1-test-reversal"), EntityId, reversalCompleted.Id,
                "rel1-r102-supplier-reversal-v1:reverse", CancellationToken.None);
        Assert.Equal(PaymentBusinessState.Completed, reversal.State);
        var reversedOriginal = await payments.GetAsync(tenant, EntityId, BranchId, reversalDraft.Id, CancellationToken.None);
        Assert.NotNull(reversedOriginal);
        Assert.Equal(PaymentBusinessState.Reversed, reversedOriginal!.State);
        var taxableCustomerSource = new InvoiceSourceDocumentContract("direct", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf160"), "Rel1NonStatutoryTaxFixture", "rel1-r102-tax-customer-v1", "Receivable", EntityId, BranchId,
            CustomerId, null, Cutoff, Cutoff, Cutoff, null, "EGP", "Exclusive", null, null, null,
            [new InvoiceSourceLineContract(null, null, "EA", "REL-1 non-statutory tax fixture", "1", "100", "test-only tax fixture", SourceLineReference: "REL1-R102-TAX-CUSTOMER")],
            CreationProvenance: "DirectApi");
        var taxableCustomerInvoice = await CreateOrReadFinalizedInvoiceAsync(sourceInvoices, invoicing, invoiceStates, tenant, connection, taxableCustomerSource,
            Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf161"));
        var taxableSupplierSource = new InvoiceSourceDocumentContract("purchasing", Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf162"), "Rel1NonStatutoryTaxFixture", "rel1-r102-tax-supplier-v1", "Payable", EntityId, BranchId,
            SupplierId, null, Cutoff, Cutoff, Cutoff, null, "EGP", "Exclusive", null, "REL1-R102-TAX-BILL", null,
            [new InvoiceSourceLineContract(null, null, "EA", "REL-1 non-statutory tax fixture", "1", "50", "test-only tax fixture", SourceLineReference: "REL1-R102-TAX-SUPPLIER")]);
        var taxableSupplierInvoice = await CreateOrReadFinalizedInvoiceAsync(sourceInvoices, invoicing, invoiceStates, tenant, connection, taxableSupplierSource,
            Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf163"));
        var customerTaxSnapshot = await invoiceSnapshots.GetInvoiceComplianceSnapshotAsync(tenant, EntityId, taxableCustomerInvoice.InvoiceId, CancellationToken.None);
        var supplierTaxSnapshot = await invoiceSnapshots.GetInvoiceComplianceSnapshotAsync(tenant, EntityId, taxableSupplierInvoice.InvoiceId, CancellationToken.None);
        Assert.NotNull(customerTaxSnapshot);
        Assert.NotNull(supplierTaxSnapshot);
        Assert.Equal(5m, decimal.Parse(customerTaxSnapshot!.TaxAmount, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(2.5m, decimal.Parse(supplierTaxSnapshot!.TaxAmount, System.Globalization.CultureInfo.InvariantCulture));
        var outputTax = await ledger.GetAccountBalanceAsync(tenant, entity, Account("220000"), Cutoff, Cutoff, CancellationToken.None);
        var inputTax = await ledger.GetAccountBalanceAsync(tenant, entity, Account("221000"), Cutoff, Cutoff, CancellationToken.None);
        Assert.Equal(5m, outputTax.Credit - outputTax.Debit);
        Assert.Equal(2.5m, inputTax.Debit - inputTax.Credit);
        var settledAr = await ledger.GetControlBalanceAsync(tenant, entity, "Receivable", configurationId, Cutoff);
        var settledAp = await ledger.GetControlBalanceAsync(tenant, entity, "Payable", configurationId, Cutoff);
        var settledBank = await ledger.GetTreasuryBookBalanceAsync(tenant, entity, BankId, "EGP", Cutoff);
        Assert.Equal(1055m, settledAr.SignedBaseBalance);
        Assert.Equal(702.5m, settledAp.SignedBaseBalance);
        Assert.Equal(350m, settledBank.SignedCurrencyBalance);
        var remainingReceivables = await subledger.ListOpenItemsAsync(tenant, new(entity, CustomerId, SubledgerDirectionContract.Receivable, true, 20, null, CurrencyCode: "EGP"), CancellationToken.None);
        var remainingPayables = await subledger.ListOpenItemsAsync(tenant, new(entity, SupplierId, SubledgerDirectionContract.Payable, true, 20, null, CurrencyCode: "EGP"), CancellationToken.None);
        Assert.Equal(1055m, remainingReceivables.Items.Sum(item => (item.Polarity == SubledgerPolarityContract.Debit ? 1m : -1m) * decimal.Parse(item.OpenBaseCarryingAmount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(702.5m, remainingPayables.Items.Sum(item => (item.Polarity == SubledgerPolarityContract.Credit ? 1m : -1m) * decimal.Parse(item.OpenBaseCarryingAmount, System.Globalization.CultureInfo.InvariantCulture)));
        output.WriteLine($"scope={TenantId:D}/{EntityId:D}; cutoff={Cutoff:yyyy-MM-dd}; currency=EGP; configuration={configurationId:D}");
        output.WriteLine($"ledgerOpeningBatch={ledgerBatchId:D}; postedEntry={opening.PostedEntryId:D}; subledgerOpeningBatch={subledgerBatchId:D}");
        output.WriteLine($"opening AR=1000; AP=650; bank={BankId:D}:300; cash={CashId:D}:200; equity credit=850; balanced GL total=1500");
        output.WriteLine($"opening-subledger-batch={subledgerBatchId:D}; its exact batch validation was captured before subsequent dated transactions; final signed controls are reported below");
        output.WriteLine($"treasury book bank={bank.SignedCurrencyBalance}; cash={cash.SignedCurrencyBalance}; ledger lines bank={bank.PostedLineCount}; cash={cash.PostedLineCount}");
        output.WriteLine($"customerInvoice={customerInvoice.InvoiceId:D}/{customerInvoice.JournalEntryId:D}; net=100; supplierInvoice={supplierInvoice.InvoiceId:D}/{supplierInvoice.JournalEntryId:D}; net=50; creditNote={correction.InvoiceId:D}/{correction.JournalEntryId:D}; net=50; originalSnapshotPreserved=true");
        output.WriteLine($"receipt={receipt.Id:D}; amount=100; applicationBatch={(receiptApplication?.BatchId.ToString("D") ?? "previously-persisted")}; supplierPayment={supplierPayment.Id:D}; amount=50; applicationBatch={(supplierApplication?.BatchId.ToString("D") ?? "previously-persisted")}; pre-tax AR after correction/settlement=950; AP=650; final including test-only tax AR=1055/AP=702.5; bank={settledBank.SignedCurrencyBalance}");
        output.WriteLine($"unapplied supplier payment={reversalDraft.Id:D}; reversal payment={reversal.Id:D}; amount=10; originalState={reversedOriginal.State}; reversalState={reversal.State}; reversal journal restores AP/bank balances");
        output.WriteLine($"test-only non-statutory tax fixtures: customer={taxableCustomerInvoice.InvoiceId:D}/{taxableCustomerInvoice.JournalEntryId:D} net=100 tax=5 output-tax-credit=5; supplier={taxableSupplierInvoice.InvoiceId:D}/{taxableSupplierInvoice.JournalEntryId:D} net=50 tax=2.5 input-tax-debit=2.5; no country pack or tax registration persisted");
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for REL-1 financial acceptance.");

    private static async Task<Guid?> FindIdAsync(NpgsqlConnection connection, string sql, Guid tenant, Guid entity, string identity)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(tenant);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(identity);
        var result = await command.ExecuteScalarAsync();
        return result is Guid id ? id : null;
    }

    private static async Task<PosInvoiceResult> CreateOrReadFinalizedInvoiceAsync(IInvoicingSourceCapabilities sourceInvoices,
        IPosInvoicingCapabilities invoicing, IServiceInvoiceReadCapability invoiceStates, TenantId tenant, NpgsqlConnection connection,
        InvoiceSourceDocumentContract source, Guid correlationId)
    {
        var invoiceId = await sourceInvoices.CreateDraftFromSourceAsync(tenant, OperatorId, MembershipId, source, correlationId, CancellationToken.None);
        var state = await invoiceStates.GetServiceInvoiceStateAsync(tenant, EntityId, invoiceId, CancellationToken.None);
        return state?.Lifecycle == "Finalized"
            ? await ReadFinalizedInvoiceAsync(connection, invoiceId)
            : await invoicing.CreateAndFinalizeFromSourceAsync(tenant, OperatorId, MembershipId, source, correlationId, CancellationToken.None);
    }

    private static async Task<PosInvoiceResult> ReadFinalizedInvoiceAsync(NpgsqlConnection connection, Guid invoiceId)
    {
        await using var command = new NpgsqlCommand("select document_number,journal_entry_id from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3 and lifecycle_state='Finalized'", connection);
        command.Parameters.AddWithValue(TenantId);
        command.Parameters.AddWithValue(EntityId);
        command.Parameters.AddWithValue(invoiceId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The finalized invoice owner evidence is missing.");
        return new(invoiceId, reader.GetString(0), reader.GetGuid(1));
    }
}

/// <summary>Process-local acceptance double. It is never registered in application or Development services.</summary>
internal sealed class Rel1NonStatutoryTaxFixture : ITaxCapabilities
{
    private static readonly Guid RuleId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf170");
    private const string FixtureCode = "REL1-NONSTATUTORY-TEST";

    public Task<TaxResultContract> CalculateAsync(TaxContextContract context, CancellationToken cancellationToken = default)
    {
        var net = decimal.Parse(context.CommercialAmount, System.Globalization.CultureInfo.InvariantCulture);
        var tax = decimal.Round(net * 0.05m, 2, MidpointRounding.AwayFromZero);
        var gross = net + tax;
        var date = (context.TaxDate ?? context.SupplyDate ?? context.DocumentDate).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var line = new TaxLineContract("REL1-TEST-VAT", "REL1-TEST-5PCT", "StandardRated", "0.05", null,
            net.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), tax.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            context.TransactionCurrency, "REL1-TEST-JURISDICTION", "TEST_ONLY", "Non-statutory Development acceptance fixture", "TEST_ONLY", RuleId, "fixture-v1");
        var explanation = new TaxExplanationContract(FixtureCode, "fixture-v1", date, "REL1-TEST-JURISDICTION", "TestOnly", null, null,
            RuleId, [line.TaxCode], "HalfUp 2 decimals", "Non-statutory test-only tax fixture; not legal or statutory tax advice.",
            "Explicit test-only fixture", "Test fixture", "Test fixture", "TEST_ONLY", "Not a statutory Egyptian tax rule.");
        return Task.FromResult(new TaxResultContract("Evaluated", "StandardRated", net.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            tax.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), gross.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            [line], "REL1-TEST-JURISDICTION", "TestOnly", "fixture-v1", "rel1-nonstatutory-test-v1", explanation));
    }

    public async Task<IReadOnlyList<TaxResultContract>> CalculateBatchAsync(IReadOnlyList<TaxContextContract> contexts, CancellationToken cancellationToken = default)
    {
        var results = new TaxResultContract[contexts.Count];
        for (var index = 0; index < contexts.Count; index++) results[index] = await CalculateAsync(contexts[index], cancellationToken);
        return results;
    }

    public async Task<TaxSnapshotContract> CaptureSnapshotAsync(TaxSnapshotCaptureContract snapshot, CancellationToken cancellationToken = default)
    {
        var result = await CalculateAsync(snapshot.Context, cancellationToken);
        var taxDate = snapshot.Context.TaxDate ?? snapshot.Context.SupplyDate ?? snapshot.Context.DocumentDate;
        return new(Guid.CreateVersion7(), snapshot.SourceDocumentKind, snapshot.SourceDocumentId, snapshot.SourceLineId,
            taxDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), result.EvaluationState, result.RuleSetVersion,
            result.CalculationVersion, snapshot.Context, result, DateTimeOffset.UtcNow,
            new TaxSnapshotEvidenceContract("TestOnly", "test-only-not-statutory", "test-only", "test-only", result.JurisdictionSnapshot,
                null, result.RoundingPolicyVersion, "test-only"));
    }

    public Task<InvoiceDocumentValidationResult> ValidateInvoiceDocumentAsync(InvoiceDocumentValidationRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new InvoiceDocumentValidationResult(false, null, null, []));
}
