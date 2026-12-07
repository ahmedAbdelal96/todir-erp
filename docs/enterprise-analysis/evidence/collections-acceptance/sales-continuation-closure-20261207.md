# P5-SALES continuation closure — 2026-12-07

## Current boundary

This record is the authoritative evidence for the continuation from `b316bf6359de228a7889fbeb95206c910175f968`. It covers the delegated owner-module corrections and fresh local runtime checks. It does not authorize production exposure, P4, or `MODULE COMPLETE`.

## Implemented owner corrections

- Invoicing source creation now persists trusted provenance. Explicit `direct` requests require `DirectApi`; historical or unproven null-source documents remain `UnknownLegacyOrigin`.
- FinanceBase exposes the governed `Reporting` rate purpose. Invoicing finalization and ledger posting require an immutable approved FX snapshot for foreign-currency documents and never invent a historical rate.
- Invoicing and POS own durable source-change markers and bounded population fingerprints; Analysis retains the distinction between a durable marker and proven population completeness.
- Service billing uses `ServiceCharge` plus the persisted charge identity under T.6 Option 2. Same-charge retries are idempotent, distinct charges produce distinct invoices, and the historical `ServiceWorkOrder` reader remains compatible.
- Correction drafts no longer populate invoice source idempotency fields when no source module exists; the relationship idempotency key remains authoritative for correction replay.
- Recommendation explanations no longer expose raw product or branch identifiers when a safe display label is unavailable; canonical internal source references remain unchanged.

## Fresh local evidence

| Gate | Result | Evidence |
|---|---|---|
| Analysis unit + PostgreSQL | PASS | Commercial analyzer `23/23`; complete Analysis `46/46` on disposable `todir_analysis_final_20261207` with separate runtime/admin connections. |
| FinanceBase | PASS | `35/35` on disposable `todir_finbase_final_20261207`. |
| Service owner integration | PASS | `2/2` on disposable PostgreSQL; per-charge identity, duplicate protection and same-charge idempotent retry. |
| Invoicing API functional coverage | PASS WITH LOCAL PERFORMANCE LIMIT | `15/16` passed on `todir_invoice_acceptance3_20261207`; the only failure was the existing 20-line finalization p95 target (409.4ms vs 300ms), with zero functional failures. |
| Real browser | PASS | `sales-intelligence-real-stack.spec.ts` `2/2` against local Vite/API/AnalysisWorker/PostgreSQL; current Sales `2,200 EGP`, evidence cap/linkage, review, idempotency, cancellation, history/entity isolation, Arabic RTL desktop/mobile, English LTR, and no mobile overflow. Fresh screenshots were inspected. |
| Real API/Worker permission probes | PASS | Runtime run `01a251d3-e4b3-7417-8642-3f0ca53c2c26`; all eight Sales permission revocation probes returned 403. |
| Collections v3 | PASS | Runtime run `01a251d4-6d63-7afe-a2ff-25ab2a19957c`; `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations, `0` unresolved references. |
| Release build | PASS | `dotnet build backend/Backend.sln -c Release --no-restore`, 0 warnings, 0 errors. |

The browser fixture retained the accepted current-period Sales oracle: `AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`, total `2,200 EGP`. A separate comparison-only prior-period disposable fixture was used to exercise recommendations; its presence is not part of the retained current-period oracle.

## Remaining boundaries

- Status remains `NOT COMPLETE`: no explicit human Product/UX acceptance was recorded in this continuation.
- The two Subledger control-total failures remain external baseline defects; no Subledger production behavior was changed.
- Historical FX policy beyond immutable FinBase snapshots, source-owned durable change-tracking guarantees beyond the proven local markers, and incompatible Service multi-charge workflow changes remain governed/deferred boundaries.
- The local Invoicing p95 target remains a measured performance limitation; no production-capacity claim is made.
