# EOE-P0-R1 Current State and Repository Reconciliation

**As of:** 2026-12-09  
**Source baseline inspected:** `7232f5688a14e103cc023b6eb3969eabe80de55a`  
**Branch:** `dev`  
**Mission status:** `NOT COMPLETE` — this records current evidence and gaps; it does not authorize P1–P7 implementation.

## Scope and denominator

The audit denominator remains the 29 canonical module packs in `docs/modules/`. Packs 04–29 have implementation evidence in the modular monolith; packs 30–32 remain documented future scope. Analysis is a cross-module capability governed by `docs/enterprise-analysis/` and Sample is a runtime fixture, not a product module.

| Area | Current inventory | Interpretation |
|---|---:|---|
| Canonical module packs | 29 | Required maturity denominator |
| Pack-covered implementation modules | 26 | Packs 04–29; source presence is not completion |
| Additional backend modules | 2 | Analysis capability and Sample fixture |
| Frontend route slices | 28 | Includes platform identity, migration, settings, and embedded Analysis consumers |
| Module manifests | 31 validated | 28 application manifests plus Core and fixture manifests |
| Development Seed stages | 29 | Strong source evidence; Analysis has no dedicated stage identified |
| Bootstrap SQL files | 324 | Current Inventory checkpoint reports 324 ordered scripts; current policy evidence is bounded to the latest verified run |
| OpenAPI documents | 9 | Contract coverage is not one complete all-module OpenAPI |

## Reconciled findings

1. Analysis is implemented: `backend/Modules/Analysis`, `backend/AnalysisWorker`, typed source contracts, routes, and Sales/Subledger consumers exist. Earlier Analysis-P0 notes claiming no runtime, schema, or frontend are stale.
2. Ledger is a backend module whose frontend representation is in Accounting and Subledger.
3. The shell has command palette, legal-entity/branch context, language, and user controls, but no unified notification bell, notification center, or My Work queue.
4. Platform approval is durable and owner/version-aware with delegation; it is not yet a unified cross-module work queue.
5. Notification persistence and delivery exist, but a user-facing recipient/read model, semantic occurrence dedupe, and owner-derived work query are not complete.
6. Current Inventory implementation and its uncommitted working tree belong to the concurrent Inventory mission. EOE-P0-R1 did not modify those files. The authorized OpenAPI documentation correction is isolated in commit `4d98df82`.
7. No authoritative low-stock threshold/replenishment policy was found in Inventory, Catalog, Purchasing, or Planning. Low-stock implementation is therefore deferred rather than invented.

## Verification performed

| Check | Result | Evidence / limitation |
|---|---|---|
| `pnpm run api:contract` | PASS | All nine OpenAPI documents validate; Inventory now includes the implemented lots, serials, balance, transfer, reservation, adjustment, and count routes. |
| `dotnet build backend/Backend.sln --configuration Debug --no-restore -p:MSBuildEnableWorkloadResolver=false -m:1` | PASS | 0 warnings, 0 errors; includes API, Worker, AnalysisWorker, DbMigrator, Inventory, and tests. |
| Local Docker service probe | PASS | PostgreSQL, Redis, RabbitMQ, ClamAV, and MinIO containers are running in the documented disposable/local stack. |
| API `/health` on `127.0.0.1:5089` | PASS | HTTP 200 `{"status":"ok"}`. |
| API `/health/ready` on `127.0.0.1:5089` | PASS | HTTP 200 `{"status":"ready"}`. |
| API `/health/live` on `127.0.0.1:5089` | PASS | HTTP 200 `{"status":"live"}`. |
| Worker bounded startup probe | PARTIAL / FAIL | Worker initialized PostgreSQL/Quartz but RabbitMQ bus startup faulted and the durable outbox cycle reported a retryable transport-unavailable state; the probe was stopped. |
| Focused Inventory `dotnet test` attempt | NOT EXECUTED | Testhost failed to connect within 90 seconds while a concurrent long-running Inventory test was already active; it was not terminated. Current Inventory checkpoint evidence remains bounded and separate. |
| Frontend tests / architecture / localization | PASS in current Inventory checkpoint | 321 frontend tests and the listed static gates are preserved as checkpoint evidence; no new EOE frontend behavior was implemented in R1. |
| Inventory PostgreSQL evidence | PASS for bounded scope | Current checkpoint records 17/17 on disposable PostgreSQL, plus Purchasing, Quality, Ledger, Catalog, FinanceBase, Architecture, Seed, and frontend evidence. It is not enterprise acceptance. |

## Evidence classification

- **PROVEN:** direct source plus a passing targeted check.
- **PRESENT — PARTIALLY VERIFIED:** source exists, but a required real-stack journey or invariant is not complete.
- **CONFIRMED GAP:** absent or materially incomplete in current source.
- **UNVERIFIED:** not safely proven because runtime, testhost, authentication, or the required scenario was unavailable.
- **APPROVED DEFERRED:** intentionally outside the current mission.

## Current high-risk findings

- The API documentation drift is corrected; endpoint behavior was not changed.
- Approval has a safe Purchasing owner path, but `NpgsqlPlatformApprovalCapability` still has an unsafe unknown-owner default to `expenses.approve`. P1 must replace that default with a fail-closed registered-owner error.
- Responsibility assignment is not an ACL and must never grant permission. Warehouse responsibility is not a new warehouse access scope; current branch/legal-entity authorization remains authoritative.
- Notification consumers still need typed recipients, semantic occurrence keys, recipient/read state, lease recovery, and bounded user queries.
- Authenticated tenant/entity/branch isolation, permission revocation, delegation expiry, worker delivery, responsive browser acceptance, performance, and user-effort measurements remain open.

## Not audited to completion

Every module lifecycle and event; all migration overlays; live authorization changes; warehouse responsibility; replenishment; global search; printing/sharing; attachment traceability; go-live readiness; external providers; runtime performance; responsive browser acceptance; and all R01–R18 journeys remain incomplete unless explicitly marked in the acceptance matrix.
