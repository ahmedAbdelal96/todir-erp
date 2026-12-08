# EOE-P0 Current State and Repository Reconciliation

**As of:** 2026-12-08  
**Baseline SHA inspected:** `2333459fb48b2b0499c2394a0df67f894cf21e0f`  
**Branch:** `dev`  
**Mission status:** `NOT COMPLETE` — this document records evidence and gaps; it does not authorize P1–P7 implementation.

## Scope and denominator

The audit denominator is the 29 canonical module packs in `docs/modules/`. Packs 04–29 have current implementation evidence in the modular monolith; packs 30–32 are documented future scope without current implementation. Analysis is a current cross-module capability governed by `docs/enterprise-analysis/`, but it has no standalone canonical pack in `docs/modules/`. Sample is a runtime fixture module, not a product module.

| Area | Observed inventory | Interpretation |
|---|---:|---|
| Canonical module packs | 29 | Required maturity denominator |
| Pack-covered implementation modules | 26 | Packs 04–29; source presence is not completion |
| Additional backend modules | 2 | Analysis capability and Sample fixture |
| Frontend route slices | 28 | Includes identity, migration, and settings platform surfaces; Analysis is embedded in Sales/Subledger |
| Module manifests | 28 application manifests | Architecture validator also sees Core and two fixture manifests: 31 total |
| Development Seed stages | 29 files/stages | Strong source evidence; Analysis has no dedicated seed stage identified |
| Bootstrap SQL files | 323 | Migration-policy validation passed |
| OpenAPI documents | 9 | Contract coverage is not one complete all-module OpenAPI |

## Corrections to earlier assumptions

1. Analysis is implemented: `backend/Modules/Analysis`, `backend/AnalysisWorker`, analysis routes, typed source contracts, and Sales/Subledger UI consumers are present. Earlier `docs/enterprise-analysis/evidence/p0/P0-01_CURRENT_STATE_EVIDENCE.md` statements that Analysis has no runtime, schema, or frontend are stale and must not be used as current evidence.
2. Ledger is a backend module but its frontend experience is represented in Accounting and Subledger rather than a separate `frontend/modules/ledger` slice.
3. The platform shell has a command palette, legal-entity and branch context, language and user controls, but no unified notification bell, notification center, or My Work queue.
4. Existing approval capability is a durable platform approval request plus delegation contract. Module-specific approval callers exist, but this is not yet a unified cross-module work queue.
5. Notification persistence and delivery exist, but current notification storage is not a user-facing inbox/read model and is not a complete work-item routing foundation.
6. Inventory source/test reconciliation is outside this documentation mission. No EOE change was made to Inventory implementation, and the build/test mismatch is recorded as an audit finding rather than silently repaired.

## Evidence classification

- **PROVEN:** directly supported by source inspection and a passing targeted check.
- **PRESENT — PARTIALLY VERIFIED:** source exists, but the required real-stack journey or invariant was not proven.
- **CONFIRMED GAP:** the required capability is absent or materially incomplete in the inspected source.
- **UNVERIFIED:** the audit could not safely prove the behavior because the runtime, test host, or source state was unavailable.
- **APPROVED DEFERRED:** documented scope exists, but the module is intentionally outside the current implementation set.

## Verification performed

| Check | Result | Evidence / limitation |
|---|---|---|
| `pnpm run architecture:modules` | PASS | 31 manifests and dependency graph validated |
| `pnpm run database:policy` | PASS | RLS/runtime-role policy validated for 8 bootstrap scripts |
| `pnpm run database:migration-policy` | PASS | 323 SQL files validated for expand/contract safety |
| `pnpm run architecture:frontend` | PASS / environment-recheck caveat | Boundary and fixture checks passed; the final wrapper recheck exited when its nested Corepack invocation tried to download pnpm and DNS was unavailable |
| `pnpm run localization:verify` | PASS | Resource parity and hardcoded-copy guard clean |
| `pnpm run api:drift` | PASS | Generated client validated for 64 paths |
| `tsc --noEmit --project tsconfig.json` | PASS | Root TypeScript check |
| `pnpm run test:frontend` | PASS | 321 passed; 0 failed, skipped, cancelled, or todo |
| `pnpm run api:contract` | FAIL | `docs/api/inventory-openapi.json` omits `GET /api/v1/inventory/legal-entities/{entityId}/lots`, while the current controller exposes it |
| `tsc --noEmit --project frontend/tsconfig.json` | UNVERIFIED | TypeScript process terminated with host out-of-memory before a source result |
| `dotnet build backend/Backend.sln --configuration Debug --no-restore -m:1` | FAIL | AnalysisWorker host out-of-memory; the audited Inventory source/test state also leaves two Inventory test references unresolved |
| Architecture/Security/SeedData no-build tests | UNVERIFIED | Testhost did not connect within 90 seconds; a 300-second ArchitectureTests retry was interrupted without a result |
| Docker service probe | PARTIAL | PostgreSQL, Redis, RabbitMQ, ClamAV, and MinIO containers are up; API, frontend, and AnalysisWorker listeners were not available |

The failures above are evidence constraints, not reasons to weaken gates. They prevent a truthful runtime or full-stack completion claim.

## Current high-risk findings

- Inventory OpenAPI drift is a concrete contract defect and must be fixed before the first Inventory-facing implementation mission.
- Notification producers are narrow module consumers (`Expenses`, `Projects`) and use untyped recipient strings; the platform store has delivery state but no recipient read/ack model, stale-claim recovery, or unified user query API.
- Approval requests have owner module/entity/version and delegation, but no unified assignee/pool/claim/work-item projection.
- Workspace home is a static launchpad, not a role-based action center. The shell has no unified My Work or notification surface.
- RLS and migration policy checks pass, but tenant isolation and legal-entity/branch isolation still require authenticated real-stack proof.
- Analysis has a meaningful architecture and runtime seam, but current evidence is split between stale P0 notes and newer source. The evidence set must be reconciled before Analysis is used as an enterprise maturity exemplar.

## Not audited to completion

The following remain unverified: every module's end-to-end lifecycle and event coverage; every migration overlay; live permission revocation and delegation; warehouse responsibility and reorder policy; global search; printing/sharing; full attachment traceability; go-live readiness; production delivery providers; runtime performance; responsive browser acceptance; and all R01–R18 journeys. These are tracked in the capability and acceptance matrices rather than inferred from source presence.

