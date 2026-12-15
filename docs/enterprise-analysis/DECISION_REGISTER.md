# Decision register

## Inventory Intelligence implementation boundary — 2026-12-15

| Decision | Current status | Boundary / evidence |
|---|---|---|
| POS completed checkout is not open demand | `IMPLEMENTED_FROM_OWNER_LIFECYCLE` | Completed checkout is fulfilled and its consumption is represented by Inventory issue movements. Do not count the same sale as outstanding demand. |
| Entity-level posted carrying value is not allocated to a branch or warehouse | `SUPPORTED_SCOPE_LIMIT` | Analysis reports only where the selected source scope supports the value; no proportional allocation or invented historical FX. |
| 20 EGP receipt + 1.25 EGP posted value correction | `REAL_SOURCE_ACCEPTANCE_PASS` | Separate approver posted the correction; independent PostgreSQL checks verified 21.25 EGP and unchanged quantity; saved entity-wide Analysis metric matched. See [acceptance evidence](evidence/inventory-intelligence-20261215/acceptance.md). |
| Inventory Intelligence revocation and refresh | `REAL_STACK_ACCEPTANCE_PASS_FOR_TESTED_BOUNDARY` | Scoped reads and review are denied after revocation. Cancelled and failed refreshes preserve the prior result; warehouse scope changes do not auto-run. |
| Movement classification and optional source failure | `VERIFIED_WITH_BOUNDARIES` | Real issue, reversal, transfer and non-valuated Sales return were classified. Optional owner timeout injections discard partial data and suppress dependent decisions. |
| Valued Sales return | `OWNER_CONTRACT_REQUIRED` | The real valued return failed with `sales.return_cross_module_failed`; Sales supplies no unit cost and Inventory requires it. Module 13 §171/§430 requires governed original/carrying context. Do not invent a cost allocation. |
| Human Product/Operational acceptance | `OUTSTANDING_SEPARATE_GATE` | Local technical evidence is not human approval, production exposure or `MODULE COMPLETE`. |

## Final engineering-gate reconciliation — 2026-12-08

The applied continuation decisions below are authoritative for the delegated implementation. Older `NEEDS_OWNER_APPROVAL`/`BLOCKED` rows remain historical policy records and do not describe missing engineering work where this table says applied.

| Decision | Current status | Boundary |
|---|---|---|
| Trusted direct provenance | `ENGINEERING_APPLIED` | `DirectApi` is required and persisted as `ConfirmedDirect`; legacy null source remains `UnknownLegacyOrigin`. |
| Frozen charges and tax-inclusive documents | `ENGINEERING_APPLIED_AND_TESTED` | Fresh finalized API fixture independently reconciles taxable/non-taxable charges and TaxInclusive amounts. |
| FinBase historical FX snapshot | `ENGINEERING_APPLIED_WITH_BOUNDARY` | Approved immutable snapshot and purpose are consumed by owner-module finalization; unsupported Analysis historical conversion remains deferred. |
| Service charge-scoped identity | `ENGINEERING_APPLIED_WITH_DEPENDENCY` | T.6 Option 2 and retry idempotency are implemented/tested; incompatible multi-charge workflow expansion remains separately governed. |
| POS source-marker lifecycle | `ENGINEERING_APPLIED_WITH_LOCAL_PROOF` | Parent/line OLD/NEW transitions, rollback, concurrency, RLS and RepeatableRead proof passed; no broader completeness guarantee is claimed. |
| Invoicing finalization performance | `ENGINEERING_APPLIED_AND_VERIFIED` | Set-based immutable snapshot writes and one atomic lifecycle/artifact batch passed five fresh 20-line p95 runs at `258.6ms`, `276.1ms`, `266.1ms`, `267.6ms`, and `268.2ms` against unchanged `300ms`. |
| Current release gate | `READY_FOR_FINAL_HUMAN_ACCEPTANCE` | Backend gates are green; explicit human Product/UX acceptance remains the final approval boundary and production exposure remains prohibited. |

## Continuation decisions applied — 2026-12-07

| Decision | Status | Applied boundary |
|---|---|---|
| Trusted Invoicing creation provenance | `ENGINEERING_APPLIED` | `direct` requires `DirectApi`; unknown historical origin remains `UnknownLegacyOrigin` and remains in financial totals. |
| Historical FX | `ENGINEERING_APPLIED_WITH_GOVERNANCE_BOUNDARY` | FinBase immutable snapshots and `Reporting` purpose are supported; foreign finalization fails closed without an approved snapshot. No rate is invented. |
| Durable source tracking | `ENGINEERING_APPLIED_WITH_LOCAL_PROOF` | Invoicing and POS own durable change markers and bounded fingerprints; completeness remains a separate proven-population contract. |
| Service billing identity | `ENGINEERING_APPLIED` | T.6 Option 2 uses `ServiceCharge` identity; same-charge retries are idempotent and historical `ServiceWorkOrder` readers remain compatible. |
| Correction idempotency | `ENGINEERING_APPLIED` | Relationship idempotency remains authoritative; invoices without a source module no longer violate source tuple constraints. |
| User-facing recommendation labels | `ENGINEERING_APPLIED` | Raw product/branch identifiers are not emitted in explanations when no authorized display label exists; canonical internal references remain available. |

These decisions do not close the separately governed Subledger defects, local Invoicing p95 limitation, deferred capability boundaries or explicit human Product/UX acceptance.

## Final local scope closure decisions — 2026-12-04

| Decision | Status | Applied boundary |
|---|---|---|
| One configurable total-run Sales fact budget | `ENGINEERING_APPLIED` | Counts all source facts across both periods and all sources; supported local default 10,000, bounded to 1..1,000,000; rejection is fail-closed before publication. The 100,000 historical artifact is not accepted capacity. |
| Materiality policy | `ENGINEERING_APPLIED_WITH_POLICY_INPUT` | Currency/rule configuration remains explicit; no threshold was invented. |
| Concentration diagnostics | `SUPPORTED_DESCRIPTIVE_ONLY` | Concentration is reported descriptively; no owner threshold or recommendation was invented. |
| Unproven historical origin | `SUPPORTED_CONSERVATIVE` | Financial amounts are retained and classified `UnknownLegacyOrigin`; identity-dependent recommendations require authorized labels/provenance. |
| Historical FX and durable change tracking | `EXPLICITLY_DEFERRED` | No unsupported conversion or durable watermark claim is made. |
| Service multi-charge attribution | `GOVERNANCE_DEPENDENCY` | Charge-scoped identity remains a separately governed Service billing dependency. |
| Legal-entity scope enforcement | `ENGINEERING_APPLIED` | Run, review and direct run-resource access validate `X-Legal-Entity-Id` against the persisted run scope. |

The two reproduced Subledger latency failures remain external baseline defects and are not waived or altered by this closure.

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| EA-001 | Manual explicit run only; no implicit Analysis runs. | Product Owner | `USER_LOCKED` | Product requirements and README contract. |
| EA-002 | Immutable historical result with provenance and filter snapshot. | Product Owner | `USER_LOCKED` | Persistence and UX contracts in this package. |
| EA-003 | Analysis is an L4 business capability, not an assumed L6 layer. | Engineering | `ENGINEERING_RECOMMENDED` | Current manifest layers and explicit host registration. |
| EA-004 | Analysis durable jobs use PostgreSQL; no new broker. | Engineering | `ENGINEERING_RECOMMENDED` | Existing PostgreSQL/RabbitMQ/Worker evidence. |
| EA-005 | Heavy computation runs in a separate minimal .NET process role. | Engineering / Operations | `APPROVED` | Product Owner authorization in the attached task on 2026-11-28; the existing operational Worker remains unchanged. |
| EA-006 | Collections Hygiene is first pilot. | Product Owner | `APPROVED` | Product Owner authorization in the attached task on 2026-11-28. |
| EA-007 | Subledger/owner capabilities are the only source path; no direct Analysis table reads. | Engineering | `USER_LOCKED` + `ENGINEERING_RECOMMENDED` | Module manifests and provider pattern. |
| EA-008 | Current-balance pilot does not promise historical knowledge-time reconstruction. | Engineering / Product | `ENGINEERING_RECOMMENDED` | Subledger pack requires immutable application history for historical aging. |
| EA-009 | No autonomous business command or “AI approval”. | Product Owner | `USER_LOCKED` | Recommendation lifecycle contract. |
| EA-010 | Commercial entitlement and quota policy. | Product Owner | `DEFERRED` | Reuse existing entitlement, activation and lifecycle projection; no parallel billing or quota engine is introduced in P2. |

### Approval closure

The Product Owner task authorization on 2026-11-28 approves PO-01 Collections Hygiene, PO-02 formal L4 Analysis, PO-03 the separate minimal worker, PO-04 reuse of existing commercial controls, PO-05 effective finance/receivables-manager authorization, and PO-06 advisory recommendations only. The implementation remains limited to the approved first vertical slice.

### Superseded statements

Any earlier statement that Planning lacks a runtime owner is `SUPERSEDED` by the current Planning closure register and repository state. The old P0 evidence is not rewritten; it remains an as-of record.

### P3 verification decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P3-001 | Receivable balances use Subledger polarity; debit is positive, credit reduces net receivables, and available credit is a separate positive metric. | Finance/domain owner | `NEEDS_OWNER_APPROVAL` | Deterministic fixture and `collections-business-acceptance.md`; approve wording and sign presentation. |
| P3-002 | Collections analysis does not claim cash collection or bank-reconciled balance without an approved Payments/Banking read capability. | Finance/domain + module owners | `ENGINEERING_RECOMMENDED` | Explicit runtime warning and definition v2; add only in a future authorized scope. |
| P3-003 | Current-source limitation remains explicit; historical knowledge-time and branch extraction are not inferred from request fields. | Product/Engineering | `APPROVED_FOR_PILOT_WITH_LIMITS` | Source contract and acceptance evidence; future scope requires owner capability. |

### P4-A engineering decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P4A-001 | Claim ordering is tenant-fair by active leased-job count; a short transaction-scoped advisory lock protects the admission decision across worker replicas. | Engineering / Operations | `ENGINEERING_RECOMMENDED` | Forward fix `analysis-forward-fix-zzz-tenant-fair-claim.sql`; concurrent Atlas/Delta PostgreSQL regression passed. This is not a commercial quota. |
| P4A-002 | Collections source pages use a partial due-date cursor index scoped by tenant and legal entity. | Engineering / Subledger | `ENGINEERING_RECOMMENDED` | Forward fix `subledger-forward-fix-analysis-due-pagination.sql`; disposable 20k plan improved from 17.423 ms seq-scan/top-N to 0.761 ms index scan. |
| P4A-003 | The 100,000 source-fact safety boundary remains unchanged until the missing 50k/100k/beyond-boundary runtime evidence is captured on a healthy disposable PostgreSQL service. | Engineering / Product | `USER_LOCKED` | Do not increase the limit from benchmark pressure; remaining matrix is a P4-A completion gate. |

### P4-B security and reliability decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P4B-001 | Analysis admission is bounded per tenant and idempotent retries return the authoritative stored status; the cap is an operational guardrail, not a commercial quota. A key owned by another actor is a generic conflict. | Engineering / Operations | `ENGINEERING_RECOMMENDED` | PostgreSQL 18/18 suite and `p4-b-security-reliability-evidence.md`; customer-visible quota remains deferred. |
| P4B-002 | Submissions, readiness, cancellation and publication revalidate worker/module lifecycle; unavailable processing fails closed without publishing partial results. | Engineering / Operations | `ENGINEERING_RECOMMENDED` | Real API/worker pause checks and lifecycle-gated code; retain kill-switch runbook for rollout. |
| P4B-003 | Analysis job claim/lease functions are not executable by PUBLIC; runtime `erp_app` grants remain explicit and RLS remains authoritative. | Security / Engineering | `APPROVED_FOR_BACKEND_GATE` | Forward-only `analysis-forward-fix-zzzz-security-hardening.sql`; real PostgreSQL privilege test passed. |
| P4B-004 | The planning baseline keeps its applied historical checksum; idempotency columns are introduced only by the existing forward-fix migration. | Engineering / Operations | `APPROVED_FOR_BACKEND_GATE` | Fresh and existing-schema DbMigrator runs passed without journal mutation. |
| P4B-005 | Broker recovery and encrypted isolated restore are proven locally, but local evidence is not a broker/DR/production-capacity certification. | Engineering / Product | `DEFERRED` | RabbitMQ interruption/recovery, logical restore and PITR drill passed on 2026-12-02; production RPO/RTO, infrastructure rollback and full role/recovery matrix remain open. |

| P4BR-001 | Recovery verification must restore into an ownership-labelled disposable PostgreSQL target, run DbMigrator, then verify role posture, FORCE RLS, tenant counts and Analysis resource counts before runtime health. | Engineering / Operations | `ENGINEERING_RECOMMENDED` | `analysis-recovery.md` and the 2026-12-02 restored `recovery_verify_a4b20261202` evidence. |
| P4BR-002 | Large-history evidence may prove bounded storage, cursor stability and tenant/entity scope without fabricating financial result graphs for synthetic rows. | Engineering / Product | `ENGINEERING_RECOMMENDED` | 51,002 restored history rows, 39 evidence rows, 35 recommendations, one result and one review; production-scale result-graph certification remains open. |

### P4-B-F final backend decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P4BF-001 | Resolve an exact authorized idempotent request before checking submission pause or new-work capacity; new admissions remain paused/capped. | Engineering / Operations | `APPROVED_FOR_BACKEND_CLOSURE` | Real HTTP proof: existing retry `202`, new key `503`, changed request `409`. |
| P4BF-002 | API worker enablement is process-local; worker readiness represents actual loop startup and recent heartbeat, with controlled restart for changes. | Engineering / Operations | `APPROVED_FOR_BACKEND_CLOSURE` | Disabled `503`, enabled `200`, queued work resumed and published once. No dynamic cluster-wide claim. |
| P4BF-003 | Strict Redis revision scope validation is restored by a forward-only migration after the HR script ordering overwrite. | Engineering / Security | `APPROVED_FOR_BACKEND_CLOSURE` | `hr-forward-fix-cache-scope-security-z.sql`; Redis acceptance `12/12`; applied journals were not rewritten. |
| P4BF-004 | Local engineering performance budgets are p95 ≤500 ms, p99 ≤1000 ms, zero errors and zero sampled lock waits for the governed Scenario C mix. | Engineering / Operations | `ENGINEERING_RECOMMENDED` | Fresh repeat passed these budgets; historical P99 variance, shared-host limits and production capacity remain explicitly recorded. |

### P5-SALES-01 Sales intelligence readiness decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P5S-001 | Finalized receivable Invoice/CreditNote/DebitNote facts are the financial source; Sales quotations/orders remain commercial intent and Analysis never reads module tables directly. | Invoicing / Sales / Analysis | `ENGINEERING_RECOMMENDED` | Actual Invoicing and Sales code audit; implement only through the approved Invoicing read capability. |
| P5S-002 | Direct invoices and converted invoices are included once; Credit Notes are negative and Debit Notes positive in the analysis period of the correction document. | Finance / Invoicing | `NEEDS_OWNER_APPROVAL` | Defined in the specification; Finance must approve signed display and correction-period policy. |
| P5S-003 | Currency output is separate by default; base-currency aggregation is allowed only with an approved frozen FX snapshot, never current FX or hidden zero conversion. | Finance / FinBase | `NEEDS_OWNER_APPROVAL` | Specification section E; source contract must expose frozen financial context. |
| P5S-004 | `document_date` is the proposed commercial period basis, with `posting_date` preserved and selectable only as an approved definition policy. | Finance Owner | `NEEDS_OWNER_APPROVAL` | Close the date-basis decision before implementation. |
| P5S-005 | `SalesMaterialityPolicyV1` is versioned and deterministic; recommendations are advisory, evidence-backed and never claim causation. | Product / Finance | `NEEDS_OWNER_APPROVAL` | Approve thresholds, concentration meaning, cap and wording. |
| P5S-006 | Analysis extends through a typed definition-handler registry while Collections v3 remains backward compatible; no plugin framework or AI/ML is introduced. | Engineering | `ENGINEERING_RECOMMENDED` | Readiness specification section J; implementation follows owner approvals. |
| P5S-007 | An Invoicing-owned snapshot/watermark capability is mandatory for completeness, replayability and publication safety. | Invoicing / Security | `BLOCKED` | Contract, permission and channel-completeness approval are prerequisites. |

### P5-SALES-02R design consistency closure decisions

| P5S-008 | Sales reconciliation uses `invoiced_net_before_corrections - eligible_credit_net + eligible_debit_net = net_invoiced_sales`; stored correction relationship amounts are evidence and never substitute for correction-document NetAmount. | Finance / Invoicing | `NEEDS_OWNER_APPROVAL` | P5-SALES-02R specification section F.1/T; no production formula is changed. |
| P5S-009 | Top-five concentration is descriptive until a minimum eligible customer population and policy are approved; the recommended design reports Top-5 plus HHI and gates recommendation emission on population/completeness/policy. | Product / Finance | `NEEDS_OWNER_APPROVAL` | Section T.5 and fixtures F31–F37; no threshold is invented. |
| P5S-010 | Document and line reads are separate keyset streams inside one Invoicing-owned read-only RepeatableRead session; snapshot identity, source watermark, known time and expiry remain distinct. | Invoicing / Security | `BLOCKED` | Section T.1–T.3; current repository has no generic durable source watermark. |
| P5S-011 | Null persisted source metadata does not prove Direct origin; facts are `UnknownLegacyOrigin` unless creation provenance proves `ConfirmedDirect`, while eligible totals remain included. | Invoicing / Finance | `NEEDS_OWNER_APPROVAL` | Section T.8 and fixtures F40–F41. |
| P5S-012 | Service multi-charge recommendation is per-charge source identity (`SourceDocumentId=ChargeId`, `SourcePurpose=ServiceCharge`) because the current WorkOrder tuple rejects differing payloads; implementation requires Service/Invoicing approval. | Service / Invoicing | `NEEDS_OWNER_APPROVAL` | Actual conflict path and alternatives are recorded in section T.6 and fixtures F44–F45. |

### P5-SALES-02R1 final contract-closure decisions

| P5S-013 | Source coverage is independently reported for every selected channel on document pages, line pages and the session aggregate, with included/excluded/unsupported/unavailable/unverified status, counts, lines, currency amounts, exclusions, warnings, population-boundary proof and watermark state. An in-scope channel that is unavailable, unsupported or unverified prevents `Complete`. | Invoicing / Finance / Security | `NEEDS_OWNER_APPROVAL` | Specification T.4 and evidence closure A; no channel may be silently omitted or zero-filled. |
| P5S-014 | Correction lineage uses stable tenant/entity document identities plus optional correction/original line identities, multi-level traversal and explicit missing/ambiguous/cyclic states. Current document-level `invoice_relationship` data does not prove universal line lineage, so line attribution fails closed unless Invoicing proves the mapping. | Invoicing / Finance | `BLOCKED` | Specification T.1/T.4 and evidence closure B; no migration or `InvoiceComplianceSnapshot` v2 change is included. |
| P5S-015 | Analysis source reads receive trusted actor/membership/tenant/entity/branch/permission context derived from existing session and authorization contracts; query scope may narrow but never widen it. Session/continuation revalidation and fail-closed mismatch behavior are mandatory. | Security / Invoicing | `NEEDS_OWNER_APPROVAL` | Specification T.1/T.4 and evidence closure C; a cursor or scope fingerprint is never an authorization grant. |
| P5S-016 | F02 is `ConfirmedDirect` only with trusted creation provenance in addition to null source metadata. F41 remains `UnknownLegacyOrigin`, stays in financial totals, and warns/suppresses channel attribution rather than being silently excluded. | Invoicing / Finance | `NEEDS_OWNER_APPROVAL` | Specification F02/O/T.8 and evidence closure D. |
| P5S-017 | Customer display uses a minimal immutable label projection from Invoicing's frozen party evidence, with stable identity, historical label, visibility result, privacy minimization and warning state. Missing display evidence preserves financial totals but suppresses customer-specific recommendations; live Directory relabeling and raw PII are prohibited. | Invoicing / Directory / Security / Product | `NEEDS_OWNER_APPROVAL` | Specification T.7 and evidence closure E; existing `InvoiceComplianceSnapshot` v2 remains unchanged. |
| P5S-018 | Source coverage carries an exact finalized-receivable document/line/currency denominator and explicit document, line and amount reconciliation results; included channel rows must reconcile and excluded/unavailable/unsupported/unverified populations remain separate. | Invoicing / Finance / Security | `NEEDS_OWNER_APPROVAL` | Final acceptance concern A; specification T.1/T.4 and evidence closure. |
| P5S-019 | Branchless source reads require trusted legal-entity/tenant scope. Branch-only assignments cannot access branchless documents; selected-branch scope never includes branchless documents; unassigned-branch scope requires the explicit trusted capability. | Security / Invoicing | `NEEDS_OWNER_APPROVAL` | Final acceptance concern B; existing controller behavior is documented in evidence and frozen into the source contract. |
| P5S-020 | Immutable historical party identity/display evidence is separate from current result/entity authorization. Denied display hides identity only and never drops financial facts or bypasses current permission. | Security / Directory / Invoicing | `ENGINEERING_RECOMMENDED` | Final acceptance concern C verified non-blocking; specification T.7 and evidence closure. |
| P5S-021 | Population-boundary proof, snapshot provenance, bounded fingerprint and durable change marker are separate facts. A fresh immutable read can be `Complete` after mandatory source/reconciliation proof without claiming durable change detection; a missing required capability remains `NotReady`. | Analysis / Invoicing / Security | `APPROVED_FOR_BACKEND_CLOSURE_WITH_OWNER_LIMIT` | P5-SALES-05 final execution evidence; `DurableChangeMarker=null` and `WatermarkAvailable=false` remain explicit. |
| P5S-022 | Recommendation policy is frozen from the execution-start configuration snapshot and resolved independently per currency/rule. An explicit policy namespace never falls back to an unrelated currency; invalid or missing policy suppresses only the affected rule/currency. | Product / Finance / Analysis | `ENGINEERING_RECOMMENDED_PENDING_OWNER_POLICY` | `MissingCurrencyPolicySuppressesOnlyThatCurrency` 11/11 and persisted policy fingerprint. |
| P5S-023 | Recommendation admission priority is High, then Medium, then Low. Mandatory canonical evidence for each admitted recommendation is reserved and deduplicated before deterministic sampling; the persisted evidence limit remains 500. | Analysis / Product | `APPROVED_FOR_BACKEND_CLOSURE_WITH_OWNER_LIMIT` | Sales matrix 1k–100k: every run 500 evidence, 0 unresolved references; skew regression retained. |
| P5S-024 | Sales performance acceptance uses a dedicated real-stack matrix at 1k/10k/20k/50k/100k facts and is not substituted by Collections measurements. | Engineering / Operations | `ENGINEERING_RECOMMENDED_LOCAL_ONLY` | `sales-performance-matrix.md`; local measurements are not production capacity certification. |
| P5S-025 | Service multi-charge attribution remains deferred until Service/Invoicing approve an independent charge identity and mutation workflow. Analysis must not infer or mutate financial truth. | Service / Invoicing / Finance | `NEEDS_OWNER_APPROVAL` | F44/F45 execution record and source contract evidence. |

### P5-SALES-05 targeted backend release-closure decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P5S-026 | Sales Analysis uses definition-scoped permissions for run creation, history, result, evidence, recommendation, review, cancellation and run-owner reads; the history endpoint accepts an additive `code=sales-intelligence` filter and enforces the scoped permission. | Analysis / Security | `APPROVED_FOR_BACKEND_CLOSURE` | Real API revocation probes returned 403 for result, evidence, recommendation and run access; seed permissions are explicit. |
| P5S-027 | Historical customer labels come only from the immutable invoicing party snapshot. If display authorization or the frozen label is unavailable, financial amounts remain included but identity-dependent recommendations and labels are suppressed. | Invoicing / Directory / Security | `ENGINEERING_RECOMMENDED` | Analyzer unit proof and persisted source projection; no live-directory relabeling or raw PII is introduced. |
| P5S-028 | Performance evidence reports generated document/line counts separately from extracted source document/line/fact counts, with period bounds and total workload. Local 50k publication passed; the 100k repetition is not accepted after local PostgreSQL became unresponsive. | Engineering / Operations | `ENGINEERING_RECOMMENDED_LOCAL_ONLY` | Calibrated matrix logs and corrected harness terminology; no production capacity claim. |

### P5-SALES integrated product acceptance decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P5S-029 | The supported v3 frontend uses the existing Analysis API with `code=sales-intelligence`; new Sales runs expose `DocumentDate` only, while persisted historical versions remain readable. | Analysis / Finance / Frontend | `APPROVED_FOR_DEVELOPMENT_CONTRACT` | Specification W.1 and frontend API/page implementation; Finance approval for any future PostingDate policy remains separate. |
| P5S-030 | Sales UI resource access is definition-scoped and fail-closed. Unfiltered generic history excludes Sales metadata; definition-bound cursors cannot cross definition/scope. | Security / Analysis | `ENGINEERING_IMPLEMENTED_RUNTIME_RERUN_REQUIRED` | Backend route/repository correction and static build pass; fresh PostgreSQL revocation/cursor proof is blocked by Docker Engine failure. |
| P5S-031 | Privacy-safe historical labels are sourced only from immutable evidence; absent display authorization hides identity-dependent content without changing financial amounts. | Security / Invoicing / Directory | `ENGINEERING_RECOMMENDED` | Analyzer and frontend unit evidence; integrated browser proof remains open. |
| P5S-032 | Integrated release acceptance cannot use mocked Sales endpoints as real-stack proof. | QA / Operations | `USER_LOCKED` | Docker/PostgreSQL recovery plus actual API/worker/browser journey is required before production exposure. |
| P5S-033 | `analysis.sales_population_limit` is a Sales dataset-limit failure and must use the existing localized business guidance; it must not surface raw backend wording. | Analysis / Frontend | `APPROVED_FOR_ENGINEERING_CLOSURE` | Fresh Sales helper assertion passes; English and Arabic `datasetLimit` messages are reused. |
| P5S-034 | New comprehensive Sales runs are `DocumentDate`-only. `PostingDate` is rejected before admission and by the analyzer fail-closed boundary; historical persisted results remain readable. | Finance / Analysis | `APPROVED_FOR_ENGINEERING_CLOSURE_WITH_HISTORICAL_LIMIT` | Fresh analyzer 16/16 and backend boundary correction; real PostgreSQL rerun remains environment-gated. |
| P5S-035 | The current F01–F50 authoritative table contains 33 PASS/PASS FOR SOURCE CONTRACT rows and 17 `DEFERRED_OWNER` rows. | QA / Product | `ENGINEERING_VERIFIED` | Independent table count on 2026-12-04; no undocumented waiver is introduced. |
| P5S-036 | Docker Engine recovery requires administrative Docker Desktop Service/WSL/Hyper-V route repair or a governed isolated CI acceptance job; shared volumes, credentials and RLS must remain untouched. | Operations / Security | `BLOCKED_EXTERNAL_ENVIRONMENT` | `com.docker.service` stopped, SCM access denied, and repeated `192.168.65.7:2376 no route to host`; evidence in `sales-runtime-recovery-acceptance.md`. |
