# P5-SALES-05 — F01–F50 execution record

**Executed:** 2026-12-04, after the targeted backend closure changes on `dev` (starting `6a3236b`).  
**Scope:** backend/runtime evidence only; no frontend code changed.  
**Status vocabulary:** `PASS` means the current executable contract was exercised and matched the expected behavior; `DEFERRED_OWNER` means the scenario requires an owner policy or source contract not present in the repository; `DEFERRED_RUNTIME` means the current source does not expose enough approved fixture data to claim execution. A deferred row is not silently treated as pass. The committed F01–F50 table currently enumerates 17 `DEFERRED_OWNER` rows; the mission brief's reference to 19 is not reproducible from the authoritative table, so no undocumented eighteenth or nineteenth case is treated as waived or passed.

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
| F02 | Direct invoice with null source plus trusted provenance | `ConfirmedDirect` | Null historical source is conservatively `UnknownLegacyOrigin`; trusted provenance contract is not persisted | DEFERRED_OWNER | `CommercialSalesAnalyzerTests`, source audit F02/F41 |
| F03 | Draft and cancelled draft | Excluded | Finalized-only owner query excludes both | PASS | Invoicing source query; Invoicing 18/18 |
| F04 | Line/document discounts | Net uses frozen source amount | Independent decimal assertion: net 90, gross 120, tax 30, discount 10; no recomputation | PASS | `DiscountTaxAndGrossValuesRemainIndependentAndTaxExclusiveNetIsUsed` |
| F05 | Taxable/non-taxable charges | Owner net/tax snapshot, no recomputation | No approved charge fixture | DEFERRED_OWNER | F05 contract row |
| F06 | Tax-inclusive invoice | Uses source NetAmount | Source contract preserves frozen NetAmount/GrossAmount/TaxAmount; analyzer assertion uses net as the financial basis | PASS FOR SOURCE CONTRACT | F04 assertion and Invoicing source |
| F07 | Invoice 1,000, credit 200, debit 50 | Signed correction semantics | Canonical 2,200 oracle includes non-POS corrections once | PASS | Sales runtime; Sales unit oracle |
| F08 | Correction crosses comparison boundary | Current/previous remain period-qualified | Performance matrix has independent 50/50 current/previous populations | PASS | Matrix report; phase evidence |
| F09 | Partial credit tied to original line | Signed partial fact, no duplicate original | No approved line-level partial-credit fixture | DEFERRED_OWNER | F09 contract row |
| F10 | Completed POS return | One negative revenue fact | Completed return included once; failed/refund paths excluded | PASS | Sales runtime; POS 32/32 |
| F11 | Product missing, description present | Total/customer retained; product unattributed | Executable unit fixture retains the financial total and emits `unattributed-product`; no product identity is invented | PASS | `MissingProductIdentityRetainsAmountsInTheUnattributedProductBucket` |
| F12 | Missing party display snapshot | Financial total retained; customer rule suppressed | Customer amounts/evidence remain, but identity-dependent `CUSTOMER_DECLINE` is suppressed when historical label is absent | PASS | `MissingHistoricalCustomerLabelRetainsAmountsButSuppressesIdentityRecommendation` |
| F13 | EGP and USD without FX | Separate currencies, no mixed total | Matrix fixture contains separate EGP/USD source facts; result publication remained bounded | PASS | Matrix report; currency policy test |
| F14 | Frozen approved FX | Base aggregate only with policy | No approved FX policy or runtime fixture | DEFERRED_OWNER | P5S-003; F14 |
| F15 | Comparison baseline zero | Absolute movement, null percentage | Non-positive baseline warning and null percentage path covered | PASS | `CommercialSalesAnalyzerTests` 15/15 |
| F16 | Comparison baseline negative | No false percentage | Non-positive baseline warning path covered | PASS | `CommercialSalesAnalyzerTests` 15/15 |
| F17 | Equal current/comparison | No material recommendation | Deterministic no-action path covered | PASS | Analyzer tests; full-range runtime |
| F18 | Customer decline | Policy-gated decline recommendation | Customer decline selected in comparison fixture with persisted evidence | PASS | Sales comparison evidence; analyzer tests |
| F19 | Product growth | Policy-gated growth recommendation | Product dimension and recommendation path exists; no separate approved owner fixture | DEFERRED_OWNER | Product policy decision |
| F20 | Top-five concentration | Descriptive until population/policy gate | No threshold invented; policy remains owner-controlled | DEFERRED_OWNER | P5S-009; F20 |
| F21 | Overlapping rules | Non-contradictory recommendations and deduped evidence | High/medium/low candidates selected independently; canonical identities deduped | PASS | Skewed selection regression; matrix reports 500/0 unresolved |
| F22 | Duplicate source key/identity | One fact or fail closed | Conflicting duplicate identities fail closed; matching identities dedupe | PASS | Analyzer tests; publication validator |
| F23 | Same IDs across entity/branch | Scope isolation | Tenant/entity/branch authorization and branch narrowing passed | PASS | Sales authorization/RLS 2/2; branch runtime evidence |
| F24 | Required source unavailable | Partial/NotReady, no company-wide Complete | Missing registry source and NotReady precedence passed | PASS | Analyzer tests; source registry correction |
| F25 | Complete below materiality | Completed result, empty recommendations | Canonical full-range completed with zero recommendations | PASS | Sales runtime `01a23e3d-29dc-7047-ae4b-ab2795454247` |
| F26 | Net/gross/tax/correction equation | Net-only signed equation | Source preserves net/gross separately; no new financial formula | PASS | Invoicing source and unit oracle |
| F27 | Relationship amount differs from net | Relationship amount evidence only | Source signs correction document net; relationship is not substituted | PASS | Invoicing source query |
| F28 | Multi-level correction graph | Resolved signed chain | No approved multi-level graph fixture | DEFERRED_OWNER | F28/T.4 |
| F29 | Missing correction parent | NotReady/suppressed correction attribution | Current source warns when correction lineage is not exactly one edge | PASS | Invoicing source; correction warning path |
| F30 | Ambiguous correction parent | NotReady, no guessed origin | Current source marks related-count != 1 incomplete | PASS | Invoicing source; fail-closed rule |
| F31 | One positive customer | Descriptive concentration only | Threshold/policy not approved | DEFERRED_OWNER | F31 |
| F32 | Two positive customers | Descriptive concentration only | Threshold/policy not approved | DEFERRED_OWNER | F32 |
| F33 | Three positive customers | Descriptive concentration only | Threshold/policy not approved | DEFERRED_OWNER | F33 |
| F34 | Four positive customers | Descriptive concentration only | Threshold/policy not approved | DEFERRED_OWNER | F34 |
| F35 | Five positive customers | Evaluate only approved policy | No production threshold invented | DEFERRED_OWNER | F35 |
| F36 | Six positive customers | Top-five and HHI diagnostic | HHI/top-five diagnostic exists; recommendation policy remains owner-controlled | DEFERRED_OWNER | F36; diagnostics code |
| F37 | Positive, negative, zero and unknown | Explicit denominator; unknown not assigned | Unknown origin retained with warning and no invented attribution | PASS | Canonical source classification; F41 |
| F38 | EGP/USD, no FX | Separate outputs | Matrix uses separate EGP/USD facts and no conversion | PASS | Matrix report |
| F39 | USD policy missing | USD recommendations suppressed only | Explicit EGP policy test suppresses USD without global fallback | PASS | `MissingCurrencyPolicySuppressesOnlyThatCurrency`; 15/15 |
| F40 | Trusted direct provenance | `ConfirmedDirect` | Provenance contract is not available in current source DTO | DEFERRED_OWNER | F40/T.8 |
| F41 | Historical null source | `UnknownLegacyOrigin`, totals retained | Null source classified conservatively and warning emitted | PASS | Canonical Sales source; source audit |
| F42 | Named POS finalized invoice | Included once as named POS | Named POS sale included; POS-origin invoice excluded | PASS | Sales runtime 2,200 oracle |
| F43 | Anonymous POS cash | Excluded from receivable invoice stream, included from POS capability | Anonymous POS included once, no duplicate invoice | PASS | Sales runtime 2,200 oracle |
| F44 | Two Service charges, same WorkOrder | Conflict/no silent append until owner identity decision | Existing Service/Invoicing tuple remains owner-limited | DEFERRED_OWNER | Service multi-charge decision |
| F45 | Retry same Service key/hash | Idempotent existing invoice | Not independently executed in Sales runtime | DEFERRED_OWNER | F45/service contract |
| F46 | Document keyset page boundary | No duplicate/omission | Real PostgreSQL cursor/session coverage passed | PASS | `AnalysisPostgresIntegrationTests` 13/13 |
| F47 | Line keyset boundary | Exact `(date, invoice, sequence, lineId)` resume | Real source cursor identity and continuation passed | PASS | `AnalysisPostgresIntegrationTests` 13/13 |
| F48 | Foreign scope cursor | Reject without disclosure | Tenant/entity/branch authorization is fail-closed; cursor scope contract covered | PASS | Sales authorization/RLS 2/2; cursor tests |
| F49 | Finalize after read session starts | Old session excludes new row | Real PostgreSQL transaction inserts/finalizes a document after session start; old session does not return it and transaction rolls back cleanup | PASS | `FinalizationAfterReadSessionStartsIsExcludedByTheRepeatableReadSnapshot` |
| F50 | Header/line residual rounding | Declared residual reconciles; other mismatch NotReady | No approved residual fixture in current runtime | DEFERRED_OWNER | F50/Finance reconciliation decision |

The record is complete as an execution record, but it is not a claim that every owner-dependent fixture is approved. Remaining owner decisions are Finance correction/date/rounding policy, Product materiality/concentration, Security scope/PII, Invoicing durable-marker/provenance, and Service multi-charge identity.
