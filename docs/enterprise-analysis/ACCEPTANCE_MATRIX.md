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

P1 approval closure is `PASS`. P2 foundation and Collections Hygiene evidence is recorded in [collections-pilot-evidence.md](evidence/collections-acceptance/collections-pilot-evidence.md); full P2 completion remains open while the independent repository gates listed there remain red.

## P2 acceptance snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P2-G01 canonical migration and Development Seed | PASS | 288 ordered scripts on a fresh disposable PostgreSQL database; no `-PreMigrationSql`. |
| P2-G02 durable Analysis reliability | PASS | PostgreSQL integration suite 5/5: idempotency, lease renewal/reclaim fencing, and bounded retry. |
| P2-G03 runtime security and isolation | PASS | Security suite 7/7 plus real HTTP validation, tenant/legal-entity scope, and review checks. |
| P2-G04 real runtime and browser journey | PASS | Separate API/AnalysisWorker, explicit run, result/history/review, and Arabic RTL Playwright 1/1. |
| P2-G05 operational performance | PARTIALLY VERIFIED | Diagnostic/load baseline recorded; p99 is intentionally insufficient at 40 samples and matched Analysis mixed-load/customer-scale evidence remains open. |
| P2-G06 repository-wide gates | OPEN | Two unrelated Planning TypeScript errors and three existing Subledger assertions remain red. |

P2 delivery status is `P2_PARTIALLY_VERIFIED`; it is not a production-capacity certification and no P3/P4 scope was started.
