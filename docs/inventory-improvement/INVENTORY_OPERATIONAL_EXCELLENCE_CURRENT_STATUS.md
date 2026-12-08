# Inventory Operational Excellence — Current Status

Status: `NOT COMPLETE — implementation evidence delivered for the verified bounded scope`

This status is bound to implementation source commit `f3b3776c26939fb319a758143cacfb770081c22f`, started from `19b6db52769bb1a392632315ea55eac8fbe1ee1e`; the final documentation delivery commit is reported separately. It does not declare `MODULE COMPLETE`, production readiness, or production capacity.

## Verified scope

- Local disposable PostgreSQL databases: historical `todir_inventory_impl_20261208`; latest `todir_inventory_acceptance_20261208`.
- Canonical migration/seed path completed locally; the database currently contains 321 applied migration rows across 30 module identifiers.
- Latest real API + PostgreSQL + Vite + Chromium rerun is not accepted as complete: the mobile/English test passed, while the desktop test was unstable on the local host. The prior 2/2 result is historical and superseded by the latest source/seed change.
- Arabic desktop, Arabic mobile form, English mobile navigation, real balance summary, real traceability rows, real route subtitles, and no document overflow were inspected.
- Inventory PostgreSQL integration: 16/16, including same-warehouse distinct-location transfer validation, atomic two-line Purchasing receipt/replay, and explicit Return operation purpose.
- Ledger: 56/56, including real broker-down/pending then broker-restored/published worker recovery.
- Catalog: 18/18 with local admin/runtime connections.
- FinanceBase: 35/35.
- Architecture: 23/23.
- SeedData: 9/9 with disposable databases and migration lease coverage.
- API Release build, Purchasing Release build, and API composition tests (5/5) passed. The latest frontend typecheck was not verified after the UOM-control changes because the TypeScript runtime failed host allocation with `VirtualAlloc ... errno=1455`; the prior frontend build/typecheck evidence is historical and superseded for final acceptance.

## Engineering corrections included

- Physical-count snapshots now allocate a distinct line identity per selected balance; the reproduced `count_line_pkey` collision is covered by PostgreSQL integration.
- Inventory read paths no longer expire reservations or write outbox messages. Expiry remains a mutation/worker concern.
- Overview counters use an authoritative server aggregate separate from bounded detail rows.
- Lots, serials, transfers, reservations, and adjustment requests use bounded server-owned list endpoints; catalog identity is enriched through the Catalog capability rather than fabricated in the UI.
- Inventory forms no longer invent product, warehouse, quantity, UOM, source, or currency values. Ambiguous warehouse selection remains explicit.
- Opening, traceability, transfer, reservation, and adjustment surfaces no longer use local demo rows or local-only lifecycle state.
- Traceability details no longer display fabricated purchase references, warehouse distributions, dates, or quantities; unavailable lineage is stated explicitly.
- App-shell session loading ignores stale pre-login responses so a valid login is not overwritten by an earlier 401 response.
- Transfer creation now requires explicit source data, uses Catalog UOMs, preserves dialog-intent identities for retry safety, displays both operational and posting dates, and permits same-warehouse movement only between distinct locations.
- The canonical development seed includes a zero-balance lot record for traceability acceptance without changing the existing stock balance oracle.

## Mandatory work still open

The implementation specification requires independent executable proof for every T01–T48 oracle, every IN00–IN35 requirement, all INV-01–28 dispositions, affected owner-module financial workflows, branch/warehouse transition authorization and revocation, large-count and >500-position behavior, and calibrated performance/user-effort measurements. Those have not all been executed in this closure run. The evidence document records the exact disposition instead of claiming a blanket pass.

Approved/deferred capabilities remain separate from mandatory work: historical FX, unproven historical origin, durable change tracking, and Service multi-charge billing are governed dependencies/deferrals from the supplied specification. They are not used as waivers for executable Inventory defects. The unstable desktop browser rerun and the host memory failure during the final typecheck remain verification gaps, not approved deferrals.

