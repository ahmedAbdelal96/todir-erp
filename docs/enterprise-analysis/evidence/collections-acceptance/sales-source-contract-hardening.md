# P5-SALES-02 — Sales source-contract hardening evidence

**Status:** design audit complete; implementation readiness remains blocked on owner approval.  
**Date:** 2026-12-03  
**Scope:** backend/source-contract and Analysis specification only. No production code, migration, API endpoint, frontend, AI/ML, runtime, build, or performance claim is made by this note.

## Audited authority and method

The audit traced the current owner code and bootstrap schema, rather than treating existing endpoints or module manifests as analytical truth:

| Owner | Audited paths | Finding |
|---|---|---|
| Invoicing | `backend/Modules/Invoicing/Entities/InvoiceAggregate.cs`, `Services/InvoicingService.cs`, `Repositories/InvoicingRepository.cs`, `Services/InvoiceSourceRequestMapper.cs`, `Shared/Contracts/InvoicingContracts.cs`, `backend/DbMigrator/Database/bootstrap/invoicing-schema.sql` | Finalized receivable invoices and immutable compliance snapshots own legal amounts, lines, dates, source metadata, and typed correction relationships. `InvoiceTotals.NetAmount` is pre-tax net after discounts and allocated charge treatment; `GrossAmount` is not the Sales metric. |
| Sales | `backend/Modules/Sales/Repositories/SalesRepository.cs`, `SalesService.cs`, `SalesReturnRepository.cs` | Quotations/orders create Invoicing drafts. A return against a finalized invoice creates a CreditNote; an order-only return has no financial document. Sales owns commercial intent and return workflow, not final sales amounts. |
| POS | `backend/Modules/POS/Repositories/PosService.cs`, POS pack `docs/modules/20_ERP_SAAS_POS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Named-customer checkout finalizes an Invoicing document. Anonymous cash checkout posts a POS cash-sale accounting fact and has no invoice; it is excluded from a finalized-receivable invoice population. Named POS returns can create a CreditNote; anonymous cash returns cannot be represented as invoice corrections. |
| Projects | `backend/Modules/Projects/Services/ProjectService.cs`, `Repositories/ProjectsRepository.cs`, `backend/DbMigrator/Database/bootstrap/projects-schema.sql`, `docs/modules/23_ERP_SAAS_PROJECTS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Projects owns billable-charge eligibility and requests an Invoicing draft. The source document uses project identity plus a request purpose and noncatalog lines; the request can allocate several charges. This is not an independent sales amount. |
| Service | `backend/Modules/Service/Repositories/ServiceService.cs`, `backend/DbMigrator/Database/bootstrap/service-schema.sql`, `docs/modules/24_ERP_SAAS_SERVICE_MAINTENANCE_FIELD_SERVICE_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Service owns service charges and requests an Invoicing draft with a noncatalog line. The current request uses `SourceDocumentId = WorkOrderId` and one line per requested charge. The Invoicing source identity is work-order scoped, so a second charge for the same work order can resolve the existing invoice without adding a line. This is an implementation/source-contract blocker, not something Analysis may repair. |
| Subledger / Collections | `backend/Shared/Contracts/SubledgerContracts.cs`, `backend/Modules/Subledger/Services/SubledgerTransactionCapability.cs`, `backend/Modules/Subledger/Repositories/SubledgerCollectionsAnalysisSource.cs` | Subledger owns receivable/payable open-item, settlement, application, and aging truth. It is downstream financial exposure, not the invoice-sales population. Sales analysis must not infer invoiced sales from open balances or settled amounts; it may use Subledger only for a separately approved receivable/collection analysis. |
| Analysis | `backend/Modules/Analysis/AnalysisModule.cs`, `CollectionsHygieneAnalyzer.cs`, `analysis-schema.sql` | Analysis owns derived result, evidence, recommendation, review, lifecycle, and publication state. It must consume an owner capability and must not read Invoicing tables directly. The existing 100,000 safety bound belongs to CollectionsHygieneAnalyzer; it is not a shared Sales or platform bound. |

## Source ownership matrix

| Source type | Authoritative owner | Eligible financial fact | Required source proof | Treatment |
|---|---|---|---|---|
| Direct customer Invoice | Invoicing | finalized receivable invoice and frozen line snapshot | source tuple may be null; final snapshot required | include; classify `Direct/UnknownOrigin`, never require Sales lineage |
| Sales quotation/order invoice | Invoicing, with Sales provenance | finalized receivable invoice | source module/purpose and opaque Sales reference when present | include once as invoice; Sales document is provenance only |
| POS named-customer invoice | Invoicing, initiated by POS | finalized receivable invoice | `pos/POSReceipt` source tuple and snapshot | include once |
| POS anonymous cash sale | POS + Accounting posting | POS cash-sale posting, no invoice | no finalized receivable invoice exists | exclude from this invoice population and report an explicit exclusion |
| POS named-customer return | Invoicing CreditNote, initiated by POS | finalized receivable CreditNote | typed relation to invoice plus frozen snapshot | include as signed correction once |
| Sales return against invoice | Invoicing CreditNote, initiated by Sales | finalized receivable CreditNote | typed relation and line references | include as signed correction once |
| Sales order-only return | Sales/inventory workflow | no legal invoice correction | no finalized receivable correction | exclude; do not infer revenue |
| Project billable charge | Projects | downstream finalized Invoicing document | project invoice request allocation and source line references | include only after Invoicing finalization; noncatalog line is valid |
| Service charge | Service | downstream finalized Invoicing document | one-to-one charge/line mapping and source identity | include only after finalization; current multi-charge/work-order behavior must be resolved |
| Payable invoice | Invoicing | payable financial fact | direction is Payable | exclude |
| Draft/cancelled draft | Invoicing | no finalized financial fact | lifecycle state | exclude |

## Financial and lineage findings

1. The metric name `gross_invoiced_sales_before_corrections` is retired. It is ambiguous because `GrossAmount` includes tax. The contract name is `invoiced_net_before_corrections`; it sums positive finalized `Invoice.NetAmount` only, by transaction currency and selected date basis.
2. `ChargeAmount` is explanatory and must not be added to `NetAmount` again. `GrossAmount`, tax, discount, charge, and rounding remain separate reconciliation fields.
3. A correction relationship amount is persisted from `GrossAmount` in the current finalization path. It is not a Sales net amount. Analysis uses the correction document snapshot `NetAmount` and the document type sign; relationship amount is validation/evidence only.
4. Corrections are followed through typed `invoice_relationship` edges. The contract must support multi-level chains (Invoice → DebitNote → CreditNote), reject missing or ambiguous parent links, detect cycles, and preserve the direct origin classification (`Direct/UnknownOrigin` is valid). It must not use a single nullable `CorrectionOriginalInvoiceId` as the only lineage representation.
5. Header facts and line facts are separate. Header totals are authoritative for total-sales metrics; line net values are authoritative for product attribution and line evidence. The contract must expose both and define a reconciliation rule. A charge line is not counted again when its allocated amount already contributes to the frozen net.
6. `ProductVariantId = null` is valid for service/project/noncatalog lines. Such lines remain in total and customer aggregates under `NonCatalogOrService`; only genuinely missing/unclassified facts use `Unclassified` and warnings.

## Source capability acceptance contract

The implementation mission must add an internal Invoicing-owned capability, not an HTTP export and not a direct-table escape hatch. The approved shape is:

```csharp
public enum SalesAnalysisBranchScopeKind { EntityWide, SelectedBranches, UnassignedBranchDocuments }
public enum SalesAnalysisDateBasis { DocumentDate, PostingDate }
public enum SalesAnalysisCompleteness { Complete, PartialWithWarnings, NotReady }

public sealed record SalesAnalysisBranchScope(
    SalesAnalysisBranchScopeKind Kind,
    IReadOnlyList<Guid> BranchIds);

public sealed record SalesAnalysisInvoiceQuery(
    Guid LegalEntityId,
    SalesAnalysisBranchScope BranchScope,
    SalesAnalysisDateBasis DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    string CurrencyMode,
    int PageSize,
    int MaxDocuments,
    int MaxLines,
    int ContractVersion);

public interface IInvoicingSalesAnalysisReadCapability
{
    Task<IInvoicingSalesAnalysisReadSession> BeginSalesAnalysisReadSessionAsync(
        TenantId tenantId,
        SalesAnalysisInvoiceQuery query,
        CancellationToken cancellationToken = default);
}

public interface IInvoicingSalesAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }
    DateTimeOffset KnownAtUtc { get; }
    DateTimeOffset ExpiresAtUtc { get; }
    Task<SalesAnalysisInvoicePage> ReadPageAsync(
        SalesAnalysisCursor? cursor,
        CancellationToken cancellationToken = default);
}
```

The concrete contract must additionally carry actor/membership authorization from the trusted context, apply tenant/entity/branch RLS, use one read-only PostgreSQL `RepeatableRead` transaction for the session, use a stable `(date,id)` keyset cursor, validate cursor hash/scope/version/expiry, honor cancellation between pages, and reject `PageSize > 500`. `MaxDocuments` and `MaxLines` are explicit caller bounds. Expiry and disposal abort the session. The read is set-based across headers, lines, snapshots, and typed relationships; no N+1 is allowed.

The page separates `Documents`, `Lines`, `CorrectionEdges`, `SourceCoverage`, and `Completeness`. Every document includes legal entity, nullable branch, both dates, direction/type/lifecycle, party snapshot, currency, all frozen totals, source tuple/version, snapshot schema, and a stable canonical document identity. Every line includes stable line identity, document identity, nullable product variant, description/UOM snapshot, signed and absolute net values, and source line reference. A page without mandatory snapshot/line/lineage facts is not silently complete.

## Scope, currency, completeness, and recommendations

- `EntityWide` means all authorized branches plus branchless documents; `SelectedBranches` means exactly the supplied non-empty IDs; `UnassignedBranchDocuments` means only `BranchId IS NULL`. An empty selected list is invalid, never all branches.
- `SeparateCurrencies` is the only default. No cross-currency totals, current FX, or missing-FX-as-zero. Historical frozen FX may support a separately approved base-currency result only when every required fact has approved evidence.
- `Complete` requires the finalized receivable invoice population and every mandatory fact to be proven. `PartialWithWarnings` is allowed only for noncritical attribution gaps such as missing product identity or excluded anonymous POS cash. `NotReady` is required for missing/unsupported snapshots, invalid or ambiguous correction lineage, missing mandatory header/line amounts, unavailable selected source coverage, or an unknown population boundary.
- Materiality is currency-aware. There is no universal `100 EGP` floor. `SalesMaterialityPolicyV1` must carry per-currency absolute floors or a declared missing-policy behavior; no recommendation is emitted when the applicable policy is missing.
- Top-five concentration is `sum(top min(5, positive-customer-count) current positive net) / sum(all positive customer net)`. It cannot false-trigger merely because fewer than five positive customers exist. The denominator and positive-customer count are persisted.
- Recommendation selection is deterministic: calculate all approved rules, order each rule by stable rule priority, currency, absolute impact descending, and canonical subject identity; select at most the rule limit; deduplicate by canonical recommendation identity; reserve mandatory evidence for every selected recommendation; deduplicate mandatory evidence; then fill the remaining budget with the existing sampling policy. The hard persisted evidence bound remains 500. Publication fails closed if any emitted recommendation lacks persisted evidence.

## Channel and owner decision packet

| Owner | Recommended decision | Alternatives | Impact / blocker |
|---|---|---|---|
| Invoicing | approve the typed read session, immutable snapshot/line contract, multi-level lineage, and explicit completeness states | expose an HTTP export; direct Analysis SQL | capability preserves ownership and RLS; implementation is blocked until approved |
| Finance | approve `DocumentDate` and `PostingDate` as explicit definition choices, use net-before-tax semantics, and reject correction gross as Sales net | force one date; use gross | affects period reconciliation and correction accuracy; no production implementation before sign-off |
| Product | approve per-currency materiality policy and concentration semantics with `min(5,n)` | universal floor; require five customers | prevents small-population false recommendations; policy missing is a blocker |
| Security | approve definition-scoped permissions, trusted scope, branchless semantics, and PII-minimal evidence | broad analysis role; raw party data | source capability must re-check visibility and never disclose out-of-scope existence |
| Service | resolve source identity as one invoice per charge or one aggregate work-order invoice, with every charge mapped to a persisted line | keep current work-order identity | current second-charge path can reuse an invoice without adding a line; this blocks complete Service attribution |

## Required fixture additions

Retain F01–F25 and add: multi-level correction lineage; missing correction link; ambiguous correction link; gross-versus-net relationship amount; direct invoice versus unknown legacy origin; multiple Service charges per work order; anonymous POS exclusion; POS return CreditNote; Sales return without CreditNote; project/service noncatalog lines; polymorphic source line references; entity-wide/selected/branchless scopes; header-versus-line net reconciliation; allocated-charge no-double-count; unsupported/missing snapshot; concurrent finalization under `RepeatableRead`; no duplicate/no omission across pages; tenant/entity/branch isolation; PII minimization; separate currencies and missing FX; missing per-currency policy; fewer-than-five positive customers; and deterministic recommendation/evidence reservation under overlapping rules.

## Closure boundary

This evidence closes the P5-SALES-02 design-audit deliverable only. It does not implement the capability, modify approved formulas, create migrations, certify runtime, or authorize P4/P5 production implementation. The exact backend implementation and PostgreSQL/worker/security acceptance remain a later mission after owner approvals.
