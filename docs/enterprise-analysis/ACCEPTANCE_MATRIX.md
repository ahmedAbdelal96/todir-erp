# P1 acceptance matrix

| Gate | Result | Evidence / condition |
|---|---|---|
| P1-G01 current state reconciled | PASS | [CURRENT_STATE_RECONCILIATION.md](CURRENT_STATE_RECONCILIATION.md); current commit and manifests inspected. |
| P1-G02 P0 continuity | PASS | [P0 final handoff](evidence/p0/P0_FINAL_ACCEPTANCE_AND_HANDOFF.md); no P0 reopening. |
| P1-G03 product value and ranked pilots | PASS | [PRODUCT_AND_PILOT_DOSSIER.md](PRODUCT_AND_PILOT_DOSSIER.md). |
| P1-G04 pilot selected | PASS | Product Owner authorization selects Collections Hygiene. |
| P1-G05 module boundary | PASS | Analysis recommended as formal L4 business module; no assumed L6. |
| P1-G06 owner truth/no duplicates | PASS | Source/temporal contract and current module packs. |
| P1-G07 worker/execution design | PASS | Separate minimal process approved; operational Worker remains unchanged. |
| P1-G08 reliability semantics | PASS | At-least-once processing, fenced effectively-once publication, retry/cancel/backpressure defined. |
| P1-G09 persistence/history | PASS | Immutable results, provenance and mutable operational status separated. |
| P1-G10 temporal/financial truth | PASS | Explicit valid/knowledge/document/due/settlement/cutoff semantics; unsupported history rejected. |
| P1-G11 recommendation lifecycle | PASS | Deterministic facts-to-review lifecycle; no autonomous command. |
| P1-G12 security/tenant isolation | PASS | Existing effective access/RLS reused; permission matrix defined. |
| P1-G13 entitlement/commercial policy | PASS WITH DEFERRED COMMERCIAL DETAIL | Existing entitlement/activation/lifecycle projection is reused; no parallel quota or billing engine is in scope. |
| P1-G14 UX/navigation | PASS | Business route in owner module, no global AI navigation, explicit run UX. |
| P1-G15 API/implementation contracts | PASS | Proposed routes/DTO/auth/status/errors are labelled unimplemented. |
| P1-G16 performance contract | PASS | Methodology, percentiles, resource signals and dataset limits defined; budgets proposed only. |
| P1-G17 pilot specification | PASS | [PILOT_SPECIFICATION.md](PILOT_SPECIFICATION.md) follows the repository template. |
| P1-G18 P2 blueprint | PASS | [P2_EXECUTION_BLUEPRINT.md](P2_EXECUTION_BLUEPRINT.md), implementation authorized by the task decision. |
| P1-G19 approval brief | PASS | Product Owner decisions are explicit and recorded in [DECISION_REGISTER.md](DECISION_REGISTER.md). |
| P1-G20 documentation integrity | PASS | [DOCUMENTATION_VERIFICATION.md](DOCUMENTATION_VERIFICATION.md); checksums/links validated before commit. |

P1 approval closure is `PASS`. P2 foundation and Collections Hygiene evidence is recorded in [collections-pilot-evidence.md](evidence/collections-acceptance/collections-pilot-evidence.md) and [mixed-load.md](evidence/collections-acceptance/mixed-load.md).

## P2 acceptance snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P2-G01 canonical migration and Development Seed | PASS | 288 ordered scripts on a fresh disposable PostgreSQL database; no `-PreMigrationSql`. |
| P2-G02 durable Analysis reliability | PASS | PostgreSQL integration suite 8/8: idempotency, lease renewal/reclaim fencing, bounded retry, concurrent claim, cancellation fences, and permanent failure. |
| P2-G03 runtime security and isolation | PASS | Security suite 7/7 plus real HTTP validation, tenant/legal-entity scope, and review checks. |
| P2-G04 real runtime and browser journey | PASS | Separate API/AnalysisWorker, explicit run, result/history/evidence/review, and real-stack Playwright 2/2 covering Arabic RTL, no auto-run, idempotency, English/LTR and mobile overflow. |
| P2-G05 operational performance | PASS WITH LOCAL LIMITS | Two reordered A–E runs used 240 requests/scenario, 24 warm-up requests, operational concurrency 8, Analysis concurrency 4 and 20,000 synthetic open items. The corrected one-process HttpClient harness mixed 192 exposure reads, 24 open-item reads and 48 safe application previews per scenario; p50/p95/p99, throughput, errors, connections, locks, overlap and resource samples are recorded. P99 is measured but shared-host variance remains; production capacity is explicitly deferred. |
| P2-G06 repository-wide gates | PASS FOR P2 / EXTERNAL REDS RECORDED | P2 builds and tests pass. The broader Subledger suite is 39/41 because two pre-existing performance-fixture assertions fail; no Analysis regression or production-logic change was used to mask them. |

P2 delivery status is `P2_COMPLETE`; it is not a production-capacity certification and no P3/P4 scope was started.
