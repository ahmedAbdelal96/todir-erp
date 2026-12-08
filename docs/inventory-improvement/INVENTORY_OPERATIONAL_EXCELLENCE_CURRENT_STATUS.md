# Inventory Operational Excellence — Current Status

Status: `NOT COMPLETE — implementation evidence delivered for the verified bounded scope`

This status is bound to implementation commit `dc3e6de850a0788baeaeaa895abcc36bde05e660`, started from `19b6db52769bb1a392632315ea55eac8fbe1ee1e`. The source implementation is unchanged by the documentation-binding commit that follows. It does not declare `MODULE COMPLETE`, production readiness, or production capacity.

## Verified scope

- Local disposable PostgreSQL database: `todir_inventory_impl_20261208`.
- Canonical migration/seed path completed locally; the database currently contains 321 applied migration rows across 30 module identifiers.
- Real API + PostgreSQL + Vite + Chromium journey passed: 2/2.
- Arabic desktop, Arabic mobile form, English mobile navigation, real balance summary, real traceability rows, real route subtitles, and no document overflow were inspected.
- Inventory PostgreSQL integration: 14/14.
- Ledger: 56/56, including real broker-down/pending then broker-restored/published worker recovery.
- Catalog: 18/18 with local admin/runtime connections.
- FinanceBase: 35/35.
- Architecture: 23/23.
- SeedData: 9/9 with disposable databases and migration lease coverage.
- API Release build, frontend typecheck, and frontend Release build passed.

## Engineering corrections included

- Physical-count snapshots now allocate a distinct line identity per selected balance; the reproduced `count_line_pkey` collision is covered by PostgreSQL integration.
- Inventory read paths no longer expire reservations or write outbox messages. Expiry remains a mutation/worker concern.
- Overview counters use an authoritative server aggregate separate from bounded detail rows.
- Lots, serials, transfers, reservations, and adjustment requests use bounded server-owned list endpoints; catalog identity is enriched through the Catalog capability rather than fabricated in the UI.
- Inventory forms no longer invent product, warehouse, quantity, UOM, source, or currency values. Ambiguous warehouse selection remains explicit.
- Opening, traceability, transfer, reservation, and adjustment surfaces no longer use local demo rows or local-only lifecycle state.
- Traceability details no longer display fabricated purchase references, warehouse distributions, dates, or quantities; unavailable lineage is stated explicitly.
- App-shell session loading ignores stale pre-login responses so a valid login is not overwritten by an earlier 401 response.

## Mandatory work still open

The implementation specification requires independent executable proof for every T01–T48 oracle, every IN00–IN35 requirement, all INV-01–28 dispositions, affected owner-module financial workflows, branch/warehouse transition authorization and revocation, large-count and >500-position behavior, and calibrated performance/user-effort measurements. Those have not all been executed in this closure run. The evidence document records the exact disposition instead of claiming a blanket pass.

Approved/deferred capabilities remain separate from mandatory work: historical FX, unproven historical origin, durable change tracking, and Service multi-charge billing are governed dependencies/deferrals from the supplied specification. They are not used as waivers for executable Inventory defects.

