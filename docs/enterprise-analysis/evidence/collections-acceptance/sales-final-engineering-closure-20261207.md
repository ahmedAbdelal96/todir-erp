# Historical P5-SALES backend engineering gate — 2026-12-07

## Authoritative status

`NOT COMPLETE`. This record supersedes the stale performance and Subledger classifications in earlier continuation records for the checks it names. It does not authorize production exposure, P4, frontend changes, or `MODULE COMPLETE`.

Starting repository SHA: `79ab21925ee8c418c0772611fa34d5d3bd3a8246`.

## Corrections implemented

- Invoicing finalization now reuses the immutable draft financial/source context, batches the final snapshot/artifact writes, carries the resolved Ledger configuration/base currency into posting, and overlaps independent owner reads/calculation lookups. The fixed 300 ms assertion remains unchanged.
- POS source markers now process `OLD` and `NEW` eligibility for parent and line mutations. Completed sale/return insertion, eligibility changes, permitted deletion, finalization/completion, correction/return lifecycle and line/relationship changes advance the tenant/legal-entity marker atomically. Existing rows are backfilled at revision 1 without overwriting newer revisions.
- DbMigrator maintenance authorization explicitly covers the marker backfill tables while preserving FORCE RLS and runtime/admin credential separation.
- An executable owner-module fixture now finalizes both taxable/non-taxable charges and a tax-inclusive document with independent expected totals and SQL snapshot reconciliation.

## Local executable evidence

| Gate | Result | Exact evidence |
|---|---|---|
| Invoicing Release build | PASS | `dotnet build backend/Modules/Invoicing/Invoicing.csproj -c Release --no-restore`, 0 warnings/errors |
| Integration Release build | PASS | `dotnet build backend/Tests/Integration/IntegrationTests.csproj -c Release --no-restore`, 0 warnings/errors |
| DbMigrator Release build | PASS | `dotnet build backend/DbMigrator/DbMigrator.csproj -c Release --no-restore`, 0 warnings/errors |
| Analysis | PASS | `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj -c Release --no-build`: 46/46 |
| FinanceBase / Service / Invoicing / POS units | PASS | 35/35, 5/5, 20/20, 32/32 |
| Invoicing API functional integration | PASS | Fresh clone `todir_invoice_final_20261208`: 15/15; finalization/idempotency subset: 6/6 |
| Tax/charge acceptance | PASS | Fresh clone `todir_invoice_tax_final2_20261208`: `FinalizedTaxInclusiveAndTaxTreatmentChargesRemainIndependentlyReconciled` 1/1 |
| Subledger | PASS on clean fixture | Fresh clone `todir_subledger_final_20261208`: 42/42 |
| Security | PASS | `dotnet test backend/Tests/Security/SecurityTests.csproj -c Release --no-build` with disposable admin connection: 7/7 |
| Architecture | PASS | `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj -c Release --no-build`: 23/23 |
| Source marker migration | PASS | Canonical DbMigrator applied/verified 320 ordered scripts; marker migration recorded under module `pos` |

The 15/15 Invoicing result is the complete pre-addition integration set; the additional tax/charge fixture is independently 1/1. A final complete rerun after the new fixture is required before technical acceptance.

## Invoicing performance investigation

The deterministic test remained `FinalizationLatencyAndFiveHundredLinePreviewUseBoundedBatchWork` with its `20-line p95 <= 300 ms` assertion intact. Equivalent local no-marker runs measured the baseline worktree around `455.6–466.4 ms` p95 and the candidate before the correction around `472.2–491.6 ms`. The candidate after overlapping independent reads, removing repeated immutable reads, batching final artifacts, and reducing Ledger context/base-currency round trips measured:

```text
IV24 finalization, 1 line, samples=10, p50=304.8ms, p95=357.4ms, errors=0
IV24 finalization, 20 lines, samples=30, min=276.5ms, p50=316.6ms, p95=354.7ms, p99=360.9ms, max=360.9ms, errors=0
```

Phase tracing attributed the regression primarily to serial cross-owner database round trips: draft/calculation, lock/sequence/configuration, Ledger posting, Subledger open-item creation, and persistence. Source-marker triggers were not the cause: disabling those triggers in an equivalent candidate run did not improve p95. The correction reduced the observed p95 materially but did not meet the unchanged 300 ms gate. This is a real remaining local release blocker, not a waived assertion.

## Source-marker proof

On `todir_marker_final_20261208`, canonical migration verification showed the new script applied, and the database exposed all twelve parent/line `INSERT`, `UPDATE`, and `DELETE` marker triggers for `pos_sale` and `pos_return`. A rollback probe restored the revision; a commit probe advanced it; a return-line mutation plus permitted return deletion advanced it; two concurrent commits produced revision 7 from the same marker row. Runtime RLS with tenant A returned its row and a random tenant returned zero rows. Source sessions remain tenant/legal-entity/branch scoped and RepeatableRead/read-only. The legal-entity proof is predicate/authorization based; no second-entity row was fabricated.

## Subledger disposition

The historical `-114/-50` control-total output is reproducible only when the mutating test is rerun against an already-mutated database (`todir_subledger_clean_20261208`). A fresh clone from `todir_collections_template_20261207` passed the complete suite `42/42`, including live AR/AP control totals and latency fixtures. The prior “two external Subledger defects” classification is therefore superseded as a contaminated-fixture artifact; no Subledger production code was changed.

## F01–F50 current reconciliation boundary

- `F02`: supported for trusted direct creation provenance (`DirectApi` → `ConfirmedDirect`); legacy null source remains `UnknownLegacyOrigin` and is included financially. The direct provenance contract/aggregate tests and the 15/15 Invoicing API suite cover the persisted path.
- `F05`: executable finalized taxable/non-taxable charge proof is now 1/1 with independent totals `net 115`, `tax 11`, `gross 126`, charge allocation `15`; no recomputation from mutable source rows is used.
- `F06`: executable finalized TaxInclusive proof is now 1/1 with `net 100`, `tax 10`, `gross 110`; frozen tax components and totals reconcile in SQL.
- `F14`: approved historical FX is supported only through an immutable FinBase snapshot and governed purpose; missing/unsupported rates fail closed. Analysis historical reporting conversion remains explicitly deferred, and no rate is invented.
- `F44/F45`: Service charge-scoped identity (`SourcePurpose=ServiceCharge`) is covered by the real Service cross-module fixture; same-charge retry is idempotent and a distinct charge is not silently appended to a single-charge workflow. Incompatible multi-charge workflow expansion remains a separately governed dependency.
- Other rows retain their prior executable PASS, source-contract, or explicit-deferred classification. No unexecuted financial scenario is promoted to PASS.

## Retained oracles and release boundary

The accepted real-stack Sales oracle remains `2,200 EGP` with zero unresolved evidence references. The accepted Collections v3 oracle remains gross debit `622,815 EGP`, open credit `30,550 EGP`, signed net `592,265 EGP`, 39 evidence rows, 35 recommendations, and zero unresolved references. Existing real browser screenshots and the 2/2 browser acceptance remain retained evidence because no frontend code changed; fresh human Product/UX approval is not recorded.

Remaining blockers are the measured Invoicing 20-line p95 (`354.7 ms` versus `300 ms`) and explicit human Product/UX acceptance. Production exposure remains prohibited.
# Final p95 correction and backend acceptance — 2026-12-08

This entry supersedes the 2026-12-07 performance blocker for the current source. The mission started from `6c98b9f24929029e9b1cc142ffb26bb8fb8dd0bd` and remained backend-only.

## Implemented correction

- Invoicing line amount, price, unit and tax snapshots now use bounded set-based PostgreSQL statements instead of one statement per line. Discount/charge allocations and schedules retain their existing immutable writes.
- Lifecycle transition and finalized artifacts execute in one atomic batch after all immutable child snapshots, preserving `invoicing.finalized_immutable`, draft-version checks, idempotency and rollback semantics.
- Temporary performance tracing was removed before the final measurements; no `TODIR_INVOICING_TRACE` or `LEDGER_TRACE` runtime path remains.

## Fresh local evidence after the final source change

| Gate | Result | Command / fixture |
|---|---|---|
| Invoicing API functional suite | PASS | `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --filter 'FullyQualifiedName~InvoicingApiIntegrationTests&FullyQualifiedName!~FinalizationLatencyAndFiveHundredLinePreviewUseBoundedBatchWork'`; `16/16` on `todir_invoice_func_final6_20261208`. |
| Invoicing p95 run 1 | PASS | `todir_invoice_perf_opt17_20261208`; `20-line p95=258.6ms`, `p50=234.5ms`, `p99=265.2ms`, `30` samples, zero errors. |
| Invoicing p95 run 2 | PASS | `todir_invoice_perf_opt18_20261208`; `20-line p95=276.1ms`, `p50=234.4ms`, `p99=278.0ms`, `30` samples, zero errors. |
| Invoicing p95 final post-cleanup run | PASS | `todir_invoice_perf_final19_20261208`; `20-line p95=266.1ms`, `p50=235.4ms`, `p99=266.8ms`, `30` samples, zero errors. |
| Invoicing p95 final post-Subledger-fix run | PASS | `todir_invoice_perf_final20_20261208`; `20-line p95=267.6ms`, `p50=235.4ms`, `p99=288.8ms`, `30` samples, zero errors. |
| Invoicing p95 final source run | PASS | `todir_invoice_perf_final21_20261208`; `20-line p95=268.2ms`, `p50=236.3ms`, `p99=290.1ms`, `30` samples, zero errors. |
| Focused suites | PASS | Analysis `46/46`, FinanceBase `35/35`, Service `5/5`, Invoicing unit `20/20`, POS `32/32`, Security `7/7`, Architecture `23/23`, clean Subledger `42/42`. |
| Release build | PASS | Integration and affected module Release builds completed with `0` warnings and `0` errors. |

The unchanged performance assertion remains `p95 <= 300ms`; no target, financial formula, API contract, security boundary or ownership rule was weakened. The accepted Sales `2,200 EGP` and Collections v3 `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations and zero unresolved references remain unchanged. Backend technical work is ready for final human Product/UX acceptance; this is not a production-capacity or `MODULE COMPLETE` claim.

