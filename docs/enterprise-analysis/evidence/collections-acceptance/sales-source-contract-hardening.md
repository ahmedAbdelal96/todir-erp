# P5-SALES-02R1 — Final Sales source-contract edge-closure evidence

**Status:** final contract closure complete; implementation readiness remains blocked on owner approval.  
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
| Service | `backend/Modules/Service/Repositories/ServiceService.cs`, `backend/DbMigrator/Database/bootstrap/service-schema.sql`, `docs/modules/24_ERP_SAAS_SERVICE_MAINTENANCE_FIELD_SERVICE_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Service owns service charges and requests an Invoicing draft with a noncatalog line. The current request uses `SourceDocumentId = WorkOrderId`, `SourcePurpose = ServiceWorkOrder`, a ChargeId-derived idempotency key, and one line per requested charge. A subsequent different charge is rejected by Invoicing with `invoicing.source_idempotency_conflict` after tuple locking and key/hash comparison; it is not silently reused or appended. This is an implementation/source-contract blocker, not something Analysis may repair. |
| Subledger / Collections | `backend/Shared/Contracts/SubledgerContracts.cs`, `backend/Modules/Subledger/Services/SubledgerTransactionCapability.cs`, `backend/Modules/Subledger/Repositories/SubledgerCollectionsAnalysisSource.cs` | Subledger owns receivable/payable open-item, settlement, application, and aging truth. It is downstream financial exposure, not the invoice-sales population. Sales analysis must not infer invoiced sales from open balances or settled amounts; it may use Subledger only for a separately approved receivable/collection analysis. |
| Analysis | `backend/Modules/Analysis/AnalysisModule.cs`, `CollectionsHygieneAnalyzer.cs`, `analysis-schema.sql` | Analysis owns derived result, evidence, recommendation, review, lifecycle, and publication state. It must consume an owner capability and must not read Invoicing tables directly. The existing 100,000 safety bound belongs to CollectionsHygieneAnalyzer; it is not a shared Sales or platform bound. |

## Source ownership matrix

| Source type | Authoritative owner | Eligible financial fact | Required source proof | Treatment |
|---|---|---|---|---|
| Direct/unknown customer Invoice | Invoicing | finalized receivable invoice and frozen line snapshot | source tuple may be null; final snapshot required; null alone cannot prove creation path | include in totals; classify `ConfirmedDirect` only with provenance, otherwise `UnknownLegacyOrigin` |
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
4. Corrections are followed through typed `invoice_relationship` edges. The contract must support multi-level chains (Invoice → DebitNote → CreditNote), reject missing or ambiguous parent links, detect cycles, and preserve `ConfirmedDirect` only when creation provenance proves it; a null historical source defaults to `UnknownLegacyOrigin`. It must not use a single nullable `CorrectionOriginalInvoiceId` as the only lineage representation.
5. Header facts and line facts are separate. Header totals are authoritative for total-sales metrics; line net values are authoritative for product attribution and line evidence. The contract must expose both and define a reconciliation rule. A charge line is not counted again when its allocated amount already contributes to the frozen net.
6. `ProductVariantId = null` is valid for service/project/noncatalog lines. Such lines remain in total and customer aggregates under `NonCatalogOrService`; only genuinely missing/unclassified facts use `Unclassified` and warnings.

## Source capability acceptance contract

The implementation mission must add an internal Invoicing-owned capability, not an HTTP export and not a direct-table escape hatch. The exact normative type definitions are maintained once in specification section T.1; this evidence note records the audit and acceptance constraints only.

The capability exposes `BeginSalesAnalysisReadSessionAsync`, `ReadInvoicePageAsync`, and `ReadLinePageAsync`; query, page, document, line, edge, coverage, cursor, and session metadata properties are defined only in specification section T.1.

The concrete contract must additionally carry actor/membership authorization from the trusted context, apply tenant/entity/branch RLS, use one read-only PostgreSQL `RepeatableRead` transaction for the session, use stable document and line keyset cursors, validate cursor hash/scope/version/expiry, honor cancellation between pages, and reject `PageSize > 500`. `MaxDocuments` and `MaxLines` are explicit caller bounds. Expiry and disposal abort the session. The read is set-based across headers, lines, snapshots, and typed relationships; no N+1 is allowed.

Document pages and line pages are separate. Every document includes legal entity, nullable branch, both dates, direction/type/lifecycle, party snapshot, currency, all frozen totals, source tuple/version, snapshot schema, and a stable canonical document identity. Every line includes stable line identity, document identity, nullable product variant, description/UOM snapshot, signed and absolute net values, and source line reference; line pages never repeat header totals. A page without mandatory snapshot/line/lineage facts is not silently complete.

## Scope, currency, completeness, and recommendations

- `EntityWide` requires trusted legal-entity/tenant scope and means all authorized branches plus branchless documents; `SelectedBranches` means exactly the supplied non-empty authorized non-null IDs and never includes branchless documents; `UnassignedBranchDocuments` means only `BranchId IS NULL` and requires trusted branchless access. An empty selected list is invalid, never all branches.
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
| Service | resolve source identity as one invoice per charge or one aggregate work-order invoice, with every charge mapped to a persisted line | keep current work-order identity | current second-charge path rejects a different key/hash with `source_idempotency_conflict`; this blocks complete Service attribution |

## Required fixture additions

Retain F01–F25 and add: multi-level correction lineage; missing correction link; ambiguous correction link; gross-versus-net relationship amount; direct invoice versus unknown legacy origin; multiple Service charges per work order; anonymous POS exclusion; POS return CreditNote; Sales return without CreditNote; project/service noncatalog lines; polymorphic source line references; entity-wide/selected/branchless scopes; header-versus-line net reconciliation; allocated-charge no-double-count; unsupported/missing snapshot; concurrent finalization under `RepeatableRead`; no duplicate/no omission across pages; tenant/entity/branch isolation; PII minimization; separate currencies and missing FX; missing per-currency policy; fewer-than-five positive customers; and deterministic recommendation/evidence reservation under overlapping rules.

## Actual discrepancies closed by P5-SALES-02R

| Discrepancy | Evidence | Correction |
|---|---|---|
| F.1 mixed `gross` and `net` equation | The previous specification contained `gross + debit corrections - credit corrections = net`, while the approved Sales basis is Invoicing `NetAmount`. | Replaced with `invoiced_net_before_corrections - eligible_credit_net + eligible_debit_net = net_invoiced_sales`; stored source amounts remain positive and analysis applies Invoice `+`, Debit `+`, Credit `-`. |
| Top-five `min(5,n)` treated as sufficient | Three positive customers produce a mathematically valid 100% share but not meaningful concentration evidence. | Added population count, known/unknown contribution, HHI evaluation, and recommended combined minimum-population + Top-5 + optional HHI design; thresholds remain owner decisions. |
| Service behavior described as silent reuse | `GetExistingSourceInvoiceIdAsync` locks source identity and rejects differing idempotency key or SHA-256 payload hash. | Documented exact conflict behavior and three alternatives; recommended per-charge identity pending Service/Invoicing approval. |
| Null source classified as Direct | `CreateDraftAsync(source: null)` proves only the current creation path, not historical origin. | Null-source historical facts are `UnknownLegacyOrigin` unless owner provenance proves `ConfirmedDirect`; totals remain included. |
| Read contract incomplete | Existing proposal had one page method and did not define line cursor/page, cursor binding, or snapshot/watermark distinction. | Added complete document/line types and independent keyset pagination/session rules in specification section T. |

## Design fixture additions F26–F50

These are design fixtures, not runtime test results. Each row states the raw facts, expected result/completeness, suppression behavior, owner, and verification method.

| Fixture | Scenario and raw input facts | Expected result / completeness / suppression | Owner | Verification method |
|---|---|---|---|---|
| F26 | Invoice Net=1,000, Gross=1,140, Tax=140, Credit Net=200, Debit Net=50, same EGP period | `1,000-200+50=850`; gross never enters the equation; Complete | Invoicing/Finance | Independent decimal oracle |
| F27 | Invoice Net=1,000; Credit document Net=200 but relationship amount=228 Gross | Signed correction=-200; relationship 228 is evidence only; Complete | Invoicing | Snapshot/relationship reconciliation |
| F28 | Invoice 1,000 → DebitNote 100 → CreditNote 40, all finalized | signed chain +1,+1,-1; net 1,060; Complete if all edges resolve | Invoicing | Graph traversal with cycle/parent checks |
| F29 | CreditNote missing parent edge | Preserve document fact but mark lineage NotReady; suppress correction recommendation | Invoicing | Required-edge negative fixture |
| F30 | CreditNote has two eligible parent edges | NotReady; no double-count or guessed origin | Invoicing | Ambiguity rejection |
| F31 | One positive customer, Net=1,000 | top5Share=100%, population-too-small suppression; no recommendation | Product/Finance | Concentration oracle |
| F32 | Two positive customers 900/100 | top5Share=100%, population-too-small suppression | Product/Finance | Concentration oracle |
| F33 | Three positive customers 600/300/100 | top5Share=100%, no recommendation without approved minimum population | Product/Finance | Concentration oracle |
| F34 | Four positive customers 400/300/200/100 | descriptive 100%, suppress until policy gate | Product/Finance | Concentration oracle |
| F35 | Five positive customers 400/250/150/100/100 | evaluate only approved Top-5/minimum policy; no invented threshold | Product/Finance | Policy matrix |
| F36 | Six positive customers 400/200/150/100/80/70 | top5=930, total=1,000, share=93%; HHI diagnostic also emitted | Product/Finance | Top-5 + HHI oracle |
| F37 | Positive 900, negative -200, zero 0, unknown 100 | denominator positive known policy is explicit; unknown contribution reported, not assigned | Directory/Product | Identity/completeness oracle |
| F38 | EGP and USD, no FX policy | separate currency outputs; no mixed recommendation; missing-policy suppression | Finance | Currency partition oracle |
| F39 | USD with no `SalesMaterialityPolicyV1` | totals may be Complete; USD recommendation suppressed | Product/Finance | Policy lookup negative fixture |
| F40 | Direct creation path with source null and trusted provenance | `ConfirmedDirect`; included once | Invoicing | Provenance contract fixture |
| F41 | Historical finalized source-null invoice with no provenance | `UnknownLegacyOrigin`; totals included, channel rule suppressed/warned | Invoicing | Legacy classification fixture |
| F42 | Named POS finalized invoice | Include once as NamedChannelOrigin | POS/Invoicing | Source tuple/snapshot fixture |
| F43 | Anonymous POS cash sale with accounting posting only | Excluded from finalized-receivable population; explicit coverage exclusion | POS/Accounting | Population boundary fixture |
| F44 | Two Service charges same WorkOrder, keys A/B | A creates draft; B receives `source_idempotency_conflict`, no silent reuse/append; selected Service coverage NotReady | Service/Invoicing | Actual method-path simulation design |
| F45 | Retry Service charge A same key/hash | Existing invoice ID returned; no duplicate; idempotent | Service/Invoicing | Idempotency contract fixture |
| F46 | Document page boundary after invoice date/id pair | next page uses strict keyset; no duplicate/omission | Invoicing | Ordered page oracle |
| F47 | Line page boundary with same invoice sequence neighbors | `(date,invoice,sequence,lineId)` resumes exactly; no OFFSET | Invoicing | Ordered line-page oracle |
| F48 | Cursor from another tenant/entity/branch or changed period | HMAC/scope/snapshot validation rejects; no existence disclosure | Security/Invoicing | Negative cursor matrix |
| F49 | Finalize invoice after session starts | new invoice absent from all current pages and visible only in new session | Invoicing | RepeatableRead concurrency design |
| F50 | Header Net=1,000, line sum=999.50, RoundingAdjustment=.50 | reconciliation passes; line totals are not treated as header totals; mismatch beyond declared residual is NotReady | Invoicing/Finance | Header/line residual oracle |

### Service behavior proof note

`CreateChargeAsync` has its own service-charge idempotency uniqueness on `(tenant, work_order_id, category, source_type, source_id)` and updates that charge on conflict; this is separate from Invoicing source identity. `RequestInvoiceAsync` then uses the WorkOrder tuple and ChargeId-derived key described above. `AllocateInvoiceAsync` requires an existing invoice with matching service source, party, currency and receivable direction, and its allocation table is unique per `(charge_id, invoice_id)`; it can record an approved allocation to an existing line but does not append a new line during `RequestInvoiceAsync`. `GetExistingSourceInvoiceIdAsync` and the transactional duplicate check both compare the stored idempotency key and payload hash after the advisory source lock. These facts support the conflict classification and the three alternatives in specification section T.6.

## P5-SALES-02R1 final edge closure

The following closure is based on source inspection of the current repository and is intentionally contract/documentation-only:

| Gap | Closed contract decision | Current source boundary / fail-closed rule |
|---|---|---|
| A — independent source coverage | `SourceCoverage` is a list on both document and line pages plus a session `SourceCoverageSummary`. Each of `ConfirmedDirect`, `UnknownLegacyOrigin`, `Sales`, `NamedPos`, `AnonymousPos`, `Projects` and `Service` reports population status, document/line counts, per-currency signed amounts, exclusions, unsupported/unavailable/unverified cases, warnings, boundary proof and watermark state. The session summary now carries the exact finalized-receivable document/line/currency denominator and document/line/amount reconciliation flags with failed checks. | **BLOCKER CORRECTED:** the earlier contract had counts and boundary proof but did not name the denominator/reconciliation result. Empty-but-proven is included with zero counts; anonymous POS is explicit `Excluded`; an in-scope unavailable/unsupported/unverified channel prevents `Complete`. No channel may disappear from a page or session aggregate. |
| B — correction lineage | `SalesAnalysisCorrectionEdge` now carries tenant/entity, explicit correction/original document identity, optional correction/original line identity, relation type, relationship amount, cross-period flag and lineage resolution status. | `invoice_relationship` is currently document-level; source inspection does not prove a persisted line foreign key. Line attribution is therefore `DocumentOnly`/suppressed unless Invoicing proves the mapping from frozen source references. Missing, ambiguous or cyclic graph edges are `NotReady`; relationship gross never replaces correction-document net. |
| C — trusted authorization | The contract takes `SalesAnalysisReadAuthorizationContext`, derived from the existing authenticated `SessionContext`, `AuthorizationSubject`, `IAuthorizationSubjectStore` and `IPermissionAuthorizer` boundaries. It binds actor, membership, tenant, entity, authorized branches, explicit `CanReadBranchlessDocuments`, permissions, authorization version and scope fingerprint. | **BLOCKER CORRECTED:** the earlier wording said EntityWide included branchless documents without tying that access to legal-entity/tenant scope. The existing Invoicing controllers authorize a null branch with `PermissionScope.ForLegalEntity`; branch-only permission does not authorize a branchless resource. The frozen contract now requires EntityWide/legal-entity scope for branchless documents, limits SelectedBranches to authorized non-null branches, and requires the explicit flag for UnassignedBranchDocuments. Revalidation and fail-closed mismatch behavior remain mandatory; cursor/scope fingerprint is not an authorization grant. |
| D — direct versus unknown origin | F02 requires direct-creation provenance in addition to `source=null` and yields `ConfirmedDirect`. F41 remains `UnknownLegacyOrigin`, remains in totals, and suppresses/warns channel attribution. | `CreateDraftAsync(source: null)` proves only that one current path has no source tuple; it cannot classify historical null-source rows. No totals are dropped to obtain attribution. |
| E — customer display/privacy | Analysis uses a minimal immutable `CustomerDisplay` derived from Invoicing's finalized `PartyEvidenceJson`/compliance snapshot: stable PartyId, historical label when present, visibility result, privacy-minimal marker and warnings. | No live Directory relabeling, raw party JSON, contact/address/tax/PII fields, or silent financial drop. Missing display evidence preserves totals but suppresses customer-specific recommendations. Directory visibility remains an access boundary for viewing, not a financial-population filter. |

### Source evidence for the closure

- `backend/Core/Authorization/Authorization.cs` defines `AuthorizationSubject`, scoped `PermissionScope` and `IPermissionAuthorizer`; `backend/Core/Authorization/AuthorizationStore.cs` reloads active membership/identity role assignments under tenant RLS. `backend/Core/Identity/IdentityModels.cs` defines `SessionContext` with identity, membership, tenant, entity/branch and expiry.
- `backend/Modules/Directory/Controllers/DirectoryModuleExtensions.cs` extracts trusted tenant/membership/actor claims, reloads the subject and evaluates scoped permissions. `backend/Shared/Contracts/DirectoryContracts.cs` and `backend/Modules/Directory/Services/DirectoryCapabilities.cs` prove that visible display/snapshot reads are owner capabilities, not Analysis-owned tables.
- `backend/Modules/Invoicing/DTOs/InvoiceContracts.cs` proves `InvoiceFinalizationData.PartyEvidenceJson` is part of the frozen finalization evidence. Existing `InvoiceComplianceSnapshotContract` remains unchanged; this mission only specifies the minimal projection Analysis may consume.
- `backend/DbMigrator/Database/bootstrap/invoicing-schema.sql` proves `invoice_relationship` has document identities and relationship amount but no correction-line foreign key. This is why the contract does not claim universal line-level lineage.
- `backend/Modules/Invoicing/Controllers/InvoicingModuleExtensions.cs` proves the existing authorization behavior: a non-null branch is checked with `PermissionScope.ForBranch`, while a null branch is checked with `PermissionScope.ForLegalEntity`. Therefore branch-only access cannot silently expand to branchless documents; the bulk contract now states the same rule explicitly.

### Concern classifications

| Concern | Classification | Acceptance conclusion |
|---|---|---|
| A — Source Coverage Semantics | `BLOCKER` — corrected in this closure | The missing denominator/reconciliation fields could have allowed a false `Complete`; the frozen contract now requires exact finalized-receivable denominators and reconciliation results. |
| B — Branchless Authorization | `BLOCKER` — corrected in this closure | Existing controller behavior is safe, but the previous bulk contract wording was incomplete; branchless access is now explicitly tied to legal-entity/tenant authorization. |
| C — Historical Identity vs Current Display Authorization | `NON-BLOCKING` — verified | The contract already separates immutable PartyId/historical label from current trusted result/entity permission. Denied display hides identity only; it never removes historical financial facts or lets snapshot evidence bypass current authorization. |

The five items above are design closure, not owner approval. Invoicing, Finance, Product, Security, and Service decisions remain open exactly as listed in the Decision Register.

## Closure boundary

This evidence closes P5-SALES-02R1 for final contract closure only. It does not implement the capability, modify approved formulas or `InvoiceComplianceSnapshot` v2, create migrations, certify runtime/build/PostgreSQL/performance, or authorize P4/P5 production implementation. The exact backend implementation and PostgreSQL/worker/security acceptance remain a later mission after owner approvals.
