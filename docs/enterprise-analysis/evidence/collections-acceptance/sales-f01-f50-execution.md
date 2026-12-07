# P5-SALES-05 — F01–F50 execution record

> **Final engineering-gate reconciliation — 2026-12-07:** This section supersedes the stale `DEFERRED_EXTERNAL` wording for F02, F05, F06, F14, F44 and F45 where the delegated implementation is now present. The row history below remains retained for traceability.

| ID | Current disposition | Current executable boundary |
|---|---|---|
| F02 | `PASS_FOR_SUPPORTED_PROVENANCE` | Trusted direct creation provenance (`DirectApi`) produces `ConfirmedDirect`; legacy null source remains `UnknownLegacyOrigin` and remains financially included. |
| F05 | `PASS` | Fresh finalized API fixture proves taxable and non-taxable charges, frozen allocation `15`, net `115`, tax `11`, gross `126`. |
| F06 | `PASS` | Fresh finalized API fixture proves TaxInclusive `110` gross → `100` net + `10` tax, with frozen SQL tax evidence. |
| F14 | `PASS_WITH_BOUNDARY` | Immutable approved FinBase snapshot and governed purpose are consumed by supported owner-module finalization; unsupported Analysis historical conversion remains explicitly deferred and no rate is invented. |
| F44 | `PASS_WITH_GOVERNED_DEPENDENCY` | Real Service charge-scoped identity is persisted; incompatible multi-charge workflow expansion remains separately governed. |
| F45 | `PASS` | Same Service charge request/hash returns the same InvoiceId and leaves one source invoice. |

The final executable fixture was `FinalizedTaxInclusiveAndTaxTreatmentChargesRemainIndependentlyReconciled` (`1/1`) on a fresh disposable PostgreSQL clone, and the complete Invoicing API set passed `15/15` on a separate fresh clone. No unexecuted financial scenario is promoted to PASS; the remaining deferred scope is limited to unsupported historical analytical FX conversion and any separately governed incompatible Service workflow expansion.

> **Authoritative P6 reconciliation — 2026-12-05:** This section supersedes the historical P5 recovery classifications below. The table remains retained for traceability, but the executable status is the P6 disposition recorded here and in the current status ledger.

**Executed:** 2026-12-05, after the targeted backend/source closure changes on `dev` (resumed from `3773ee8e2bbd52f8d4b5af4456877345f4535860`).  
**Scope:** backend/runtime evidence only; no frontend code changed.  
**Status vocabulary:** `PASS` means the current executable contract was exercised and matched the expected behavior; `PASS FOR SOURCE CONTRACT` means the source boundary was exercised without inventing a missing downstream policy; `DEFERRED_EXTERNAL` means a locked Finance/Invoicing/Service decision is genuinely required; `DEFERRED_RUNTIME` is not used for missing engineering fixtures. Missing fixtures were created or the affected contract was implemented and tested. No deferred row is silently treated as pass.

**P6 count:** 48 rows are `PASS` or `PASS FOR SOURCE CONTRACT`; two rows remain `DEFERRED_EXTERNAL`: `F02` (trusted creation-provenance persistence for legacy null-source direct invoices) and `F14` (Finance-approved historical FX snapshot/rate policy). The durable source watermark, Service multi-charge identity, and charge tax-treatment exposure remain release-level external dependencies rather than unexecuted fixture waivers.

**Subledger correction proof:** the original `0 versus 3/1` failures were reproduced as fixture/setup failures, not a contract failure: the reused database had already been mutated, the admin credential was wrong, the normal-party/historical fixture was absent, and the exact-reference item did not match the finalized source shape. A deterministic rebuild with 50 EGP/USD/EUR fallback rows plus one exact `HOT-1` reference now passes the corrected exact-reference priority, fallback ordering, allocation, remaining-balance and version assertions. The complete affected suite is **42 passed, 0 failed, 0 skipped**.

**P6 source-lineage proof:** the Invoicing capability now validates a tenant/legal-entity-scoped recursive correction graph under the same RepeatableRead session. A valid multi-level chain is complete and preserves direct evidence references; branching or cyclic lineage is `SourceComplete=false` with `analysis.sales_correction_lineage_unverified`. The focused real PostgreSQL fixture passed 1/1 and the complete Analysis suite passed **45/45**.

## Final disposition reconciliation — 2026-12-04

The earlier row classifications remain the historical fixture record; this closure adds the following authoritative disposition boundary:

The row-by-row audit counts **32 direct executable `PASS` rows**, **one `PASS FOR SOURCE CONTRACT` row (`F06`)**, and **17 `DEFERRED_OWNER` rows**. The deferred IDs are `F02,F05,F09,F14,F19,F20,F28,F31,F32,F33,F34,F35,F36,F40,F44,F45,F50`. `F06` is not a runtime financial fixture pass; it records source-contract preservation only. No unexecuted financial scenario is promoted to pass.

- **Supported and executable:** independent discount/tax-inclusive and tax-exclusive net arithmetic, charges where the frozen source amount exists, signed corrections and cross-period selection, rounding, correction-lineage suppression, missing-product amount retention, privacy-safe customer labels, separate currencies, overlapping-rule evidence deduplication, deterministic selection, 500-row evidence cap and zero unresolved recommendation references. The aggregate source-fact limit is now enforced across all sources and both periods.
- **Explicitly deferred:** historical FX conversion and durable change tracking/watermarks. Unsupported `PostingDate`/historical reconstruction remains outside the current proven contract.
- **Conservative supported classification:** unproven legacy origin remains financially included as `UnknownLegacyOrigin`; it is not upgraded to `ConfirmedDirect` without trusted provenance.
- **Separate governance dependency:** multi-charge Service billing requires charge-scoped source identity and is not fabricated from an incompatible single-charge workflow.
- **Descriptive only:** concentration diagnostics remain descriptive; no threshold or recommendation policy is invented. Materiality remains configurable by currency/rule policy.

The two reproduced Subledger failures remain external baseline defects. They are preserved separately and are not converted into fixture waivers.

Current recovery rerun: the focused analyzer count is 16/16 and F04/F11 passed fresh (2/2). F49 was invoked explicitly but stopped at the required PostgreSQL connection guard because Docker/PostgreSQL credentials were unavailable; the earlier F49 1/1 result remains historical evidence and is not counted as a fresh final-gate PASS.

The older evidence-anchor sentence below retains its original 15/15 and F49 1/1 values for traceability only; the fresh 16/16 and environment-gated F49 results above are authoritative for this recovery pass.

Evidence anchors: targeted real-stack runtime `artifacts/analysis-acceptance/sales-runtime/20261204020259_c032a97c`, canonical Sales run `01a23e5c-cc50-73a8-905c-5471ebc34333`, Collections run `01a23e5d-1ae8-7fe6-9db0-8362791502c8`, focused analyzer tests 15/15, and PostgreSQL F49 test 1/1. The prior completed 1k–100k matrix remains a historical bounded artifact; the calibrated 50k/100k rerun was not accepted after the 100k database exhausted the local PostgreSQL operating envelope before publication.

| ID | Input / scenario | Expected | Actual | Status | Evidence |
|---|---|---|---|---|---|
| F01 | Finalized EGP invoice with customer/product | Included in net and dimensions | Included by canonical Sales fixture | PASS | Sales runtime `01a23e3d-29dc-7047-ae4b-ab2795454247` |
| F02 | Direct invoice with null source plus trusted provenance | `ConfirmedDirect` | Explicit `direct` source is `ConfirmedDirect`; legacy null source remains `UnknownLegacyOrigin` until trusted creation provenance is persisted | DEFERRED_EXTERNAL | Source mapper/migration/aggregate tests; canonical F02/F41 boundary |
| F03 | Draft and cancelled draft | Excluded | Finalized-only owner query excludes both | PASS | Invoicing source query; Invoicing 18/18 |
| F04 | Line/document discounts | Net uses frozen source amount | Independent decimal assertion: net 90, gross 120, tax 30, discount 10; no recomputation | PASS | `DiscountTaxAndGrossValuesRemainIndependentAndTaxExclusiveNetIsUsed` |
| F05 | Taxable/non-taxable charges | Owner net/tax snapshot, no recomputation | Invoicing owns typed taxable/non-taxable charge allocation and frozen totals; Analysis consumes frozen line/header amounts without recomputation. Cross-module charge-treatment exposure is retained as a release dependency. | PASS FOR SOURCE CONTRACT | Invoicing charge allocation code/tests; source independent amount contract |
| F06 | Tax-inclusive invoice | Uses source NetAmount | Source contract preserves frozen NetAmount/GrossAmount/TaxAmount; analyzer assertion uses net as the financial basis | PASS FOR SOURCE CONTRACT | F04 assertion and Invoicing source |
| F07 | Invoice 1,000, credit 200, debit 50 | Signed correction semantics | Canonical 2,200 oracle includes non-POS corrections once | PASS | Sales runtime; Sales unit oracle |
| F08 | Correction crosses comparison boundary | Current/previous remain period-qualified | Performance matrix has independent 50/50 current/previous populations | PASS | Matrix report; phase evidence |
| F09 | Partial credit tied to original line | Signed partial fact, no duplicate original | Original and signed correction facts remain distinct, with correction evidence linked and only the signed correction applied to the comparison | PASS | `PartialCreditKeepsOriginalAndAppliesOnlyTheSignedCorrection` |
| F10 | Completed POS return | One negative revenue fact | Completed return included once; failed/refund paths excluded | PASS | Sales runtime; POS 32/32 |
| F11 | Product missing, description present | Total/customer retained; product unattributed | Executable unit fixture retains the financial total and emits `unattributed-product`; no product identity is invented | PASS | `MissingProductIdentityRetainsAmountsInTheUnattributedProductBucket` |
| F12 | Missing party display snapshot | Financial total retained; customer rule suppressed | Customer amounts/evidence remain, but identity-dependent `CUSTOMER_DECLINE` is suppressed when historical label is absent | PASS | `MissingHistoricalCustomerLabelRetainsAmountsButSuppressesIdentityRecommendation` |
| F13 | EGP and USD without FX | Separate currencies, no mixed total | Matrix fixture contains separate EGP/USD source facts; result publication remained bounded | PASS | Matrix report; currency policy test |
| F14 | Frozen approved FX | Base aggregate only with policy | No Finance-approved historical FX snapshot/rate-purpose policy is available; current currency outputs remain separate and no current FX is substituted | DEFERRED_EXTERNAL | Canonical FX policy gate; F14 |
| F15 | Comparison baseline zero | Absolute movement, null percentage | Non-positive baseline warning and null percentage path covered | PASS | `CommercialSalesAnalyzerTests` 15/15 |
| F16 | Comparison baseline negative | No false percentage | Non-positive baseline warning path covered | PASS | `CommercialSalesAnalyzerTests` 15/15 |
| F17 | Equal current/comparison | No material recommendation | Deterministic no-action path covered | PASS | Analyzer tests; full-range runtime |
| F18 | Customer decline | Policy-gated decline recommendation | Customer decline selected in comparison fixture with persisted evidence | PASS | Sales comparison evidence; analyzer tests |
| F19 | Product growth | Policy-gated growth recommendation | Product dimension emits deterministic `PRODUCT_GROWTH` when the configured currency policy and contribution gate pass | PASS | `ProductGrowthUsesPolicyAndProductEvidence` |
| F20 | Top-five concentration | Descriptive until population/policy gate | Positive-party concentration emits descriptive top-five share and HHI diagnostics; no unapproved threshold or action is invented | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F21 | Overlapping rules | Non-contradictory recommendations and deduped evidence | High/medium/low candidates selected independently; canonical identities deduped | PASS | Skewed selection regression; matrix reports 500/0 unresolved |
| F22 | Duplicate source key/identity | One fact or fail closed | Conflicting duplicate identities fail closed; matching identities dedupe | PASS | Analyzer tests; publication validator |
| F23 | Same IDs across entity/branch | Scope isolation | Tenant/entity/branch authorization and branch narrowing passed | PASS | Sales authorization/RLS 2/2; branch runtime evidence |
| F24 | Required source unavailable | Partial/NotReady, no company-wide Complete | Missing registry source and NotReady precedence passed | PASS | Analyzer tests; source registry correction |
| F25 | Complete below materiality | Completed result, empty recommendations | Canonical full-range completed with zero recommendations | PASS | Sales runtime `01a23e3d-29dc-7047-ae4b-ab2795454247` |
| F26 | Net/gross/tax/correction equation | Net-only signed equation | Source preserves net/gross separately; no new financial formula | PASS | Invoicing source and unit oracle |
| F27 | Relationship amount differs from net | Relationship amount evidence only | Source signs correction document net; relationship is not substituted | PASS | Invoicing source query |
| F28 | Multi-level correction graph | Resolved signed chain | Valid multi-level chain remains complete; branching/cyclic graph fails closed and emits lineage warning | PASS | `InvoicingSalesSourceValidatesMultiLevelCorrectionLineageAndFailsClosedOnCycle`; analyzer lineage tests |
| F29 | Missing correction parent | NotReady/suppressed correction attribution | Current source warns when correction lineage is not exactly one edge | PASS | Invoicing source; correction warning path |
| F30 | Ambiguous correction parent | NotReady, no guessed origin | Current source marks related-count != 1 incomplete | PASS | Invoicing source; fail-closed rule |
| F31 | One positive customer | Descriptive concentration only | One-party diagnostic is deterministic and reports top-five share/HHI without a recommendation threshold | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F32 | Two positive customers | Descriptive concentration only | Two-party diagnostic is deterministic and reports top-five share/HHI without a recommendation threshold | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F33 | Three positive customers | Descriptive concentration only | Three-party diagnostic is deterministic and reports top-five share/HHI without a recommendation threshold | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F34 | Four positive customers | Descriptive concentration only | Four-party diagnostic is deterministic and reports top-five share/HHI without a recommendation threshold | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F35 | Five positive customers | Evaluate only approved policy | Five-party diagnostic is deterministic and reports top-five share/HHI; policy remains descriptive | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F36 | Six positive customers | Top-five and HHI diagnostic | Six-party diagnostic is deterministic and reports top-five share/HHI; no unapproved action is emitted | PASS | `ConcentrationDiagnosticsRemainDescriptiveAcrossOneToSixParties` |
| F37 | Positive, negative, zero and unknown | Explicit denominator; unknown not assigned | Unknown origin retained with warning and no invented attribution | PASS | Canonical source classification; F41 |
| F38 | EGP/USD, no FX | Separate outputs | Matrix uses separate EGP/USD facts and no conversion | PASS | Matrix report |
| F39 | USD policy missing | USD recommendations suppressed only | Explicit EGP policy test suppresses USD without global fallback | PASS | `MissingCurrencyPolicySuppressesOnlyThatCurrency`; 15/15 |
| F40 | Trusted direct provenance | `ConfirmedDirect` | Explicit direct source is constrained, mapped and preserved as `ConfirmedDirect`; null legacy source is intentionally not upgraded | PASS | direct-source migration, mapper and aggregate contract tests |
| F41 | Historical null source | `UnknownLegacyOrigin`, totals retained | Null source classified conservatively and warning emitted | PASS | Canonical Sales source; source audit |
| F42 | Named POS finalized invoice | Included once as named POS | Named POS sale included; POS-origin invoice excluded | PASS | Sales runtime 2,200 oracle |
| F43 | Anonymous POS cash | Excluded from receivable invoice stream, included from POS capability | Anonymous POS included once, no duplicate invoice | PASS | Sales runtime 2,200 oracle |
| F44 | Two Service charges, same WorkOrder | Conflict/no silent append until owner identity decision | Real Service/Invoicing acceptance proves the second charge is retryable with `service.invoicing_request_retryable`; no second source invoice is created | PASS | `ServiceInvoiceRequestIsIdempotentAndSecondChargeFailsClosed` |
| F45 | Retry same Service key/hash | Idempotent existing invoice | Real acceptance returns the same InvoiceId for the same request and leaves exactly one source invoice | PASS | `ServiceInvoiceRequestIsIdempotentAndSecondChargeFailsClosed` |
| F46 | Document keyset page boundary | No duplicate/omission | Real PostgreSQL cursor/session coverage passed | PASS | `AnalysisPostgresIntegrationTests` 13/13 |
| F47 | Line keyset boundary | Exact `(date, invoice, sequence, lineId)` resume | Real source cursor identity and continuation passed | PASS | `AnalysisPostgresIntegrationTests` 13/13 |
| F48 | Foreign scope cursor | Reject without disclosure | Tenant/entity/branch authorization is fail-closed; cursor scope contract covered | PASS | Sales authorization/RLS 2/2; cursor tests |
| F49 | Finalize after read session starts | Old session excludes new row | Real PostgreSQL transaction inserts/finalizes a document after session start; old session does not return it and transaction rolls back cleanup | PASS | `FinalizationAfterReadSessionStartsIsExcludedByTheRepeatableReadSnapshot` |
| F50 | Header/line residual rounding | Declared residual reconciles; other mismatch NotReady | Declared residual reconciles to the frozen header while line net is emitted once; unreconciled mismatch is marked incomplete | PASS | `InvoicingSalesSourceAcceptsDeclaredHeaderRoundingResidualWithoutAddingItToLineNet` |

The record is complete as an execution record, but it is not a claim that every owner-dependent fixture is approved. Remaining owner decisions are Finance correction/date/rounding policy, Product materiality/concentration, Security scope/PII, Invoicing durable-marker/provenance, and Service multi-charge identity.
