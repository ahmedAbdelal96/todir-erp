# Current status

**Status:** `P2_COMPLETE`; Product Owner decisions PO-01 through PO-06 are approved by the task authorization.  
**As of:** 2026-11-29  
**Branch / commit:** `dev` / `42b915e36550f87f1a57c2b28c28c8ed6b8ca448` (current verified base; final delivery SHA is recorded in the handoff)

## What is true now

- P0 runtime, security and local-performance evidence remains closed in `evidence/p0/`. It is historical evidence and a local baseline, not production-capacity certification.
- Planning is now an implemented L4 business module with a manifest, schema ownership, API/worker-side registration in the API host, 14 read-only owner fact providers, lifecycle controls, and its own backend closure evidence. The old statement that Planning has no runtime owner is superseded.
- The current operational Worker is one host containing existing outbox, scheduled, integration and maintenance workloads. It does not contain an Analysis job role and it must not receive heavy Analysis work during P2.
- P2 implementation is authorized for Collections Hygiene. The Analysis foundation, separate worker, canonical migration/seed path, HTTP/browser runtime smoke, reliability evidence and bounded platform performance evidence are recorded in `evidence/collections-acceptance/`.
- Subledger owns party open-item, application, settlement and aging truth. Collections/dunning is a separate future business boundary; the recommended pilot is analysis over approved Subledger read capabilities, not a duplicate collections case system.

## Stable statuses

`USER_LOCKED`, `ENGINEERING_RECOMMENDED`, `APPROVED`, `NEEDS_OWNER_APPROVAL`, `BLOCKED`, `DEFERRED`, and `SUPERSEDED` are used throughout this package. “Recommended” is not “approved”.

## Completed P1 work

- Current-state reconciliation and ownership map.
- Ranked pilot comparison with an explicit conditional fallback.
- Recommended module boundary and worker/process design.
- Typed read-contract, temporal/financial truth, immutable-result, recommendation/review, security, UX, API and performance contracts.
- Per-analysis pilot specification using the repository template.
- P2 execution blueprint, acceptance matrix, owner brief, handoff and documentation verification.

## Remaining gates

The Product Owner authorization approved Collections Hygiene, the formal Analysis boundary, the separate Analysis worker process, reuse of existing entitlement/lifecycle controls, the authorized review role projection, and advisory-only recommendations. No P1 or future Analysis slice was started. The P2 foundation and Collections Hygiene gates pass. Two pre-existing Subledger performance-fixture assertions remain red in the broader Subledger suite; they are classified as external to Analysis and were not modified. Development Seed/local measurements are not production-capacity certification.

## P2 execution checkpoint

- Authorized scope: P1 approval closure plus the Analysis foundation and Collections Hygiene vertical slice only.
- Completed: P1 decision documents reconciled; Analysis module/schema/worker/API, Subledger read capability, seed entitlements, owning-module frontend route with history/evidence pagination, PostgreSQL reliability tests (8/8), security tests (7/7), canonical disposable migration/seed, HTTP smoke, RabbitMQ-connected smoke, real-browser acceptance (2/2), corrected A–E mixed-load evidence with two reordered 240-request repetitions, and documentation/checksum review.
- Deferred by explicit scope: production-capacity certification and customer-scale datasets. P3/P4 were not started.
- External classification: the full Subledger integration suite is 39/41; two large-scale fixture assumptions fail before Analysis-specific assertions. No Analysis or Subledger production logic was changed to force success.
- Final evidence: `evidence/collections-acceptance/collections-pilot-evidence.md`, `worker-reliability.md`, `mixed-load.md`, browser screenshots, benchmark run records, and historical P0/P1 evidence.

## Consolidated P2 gap audit

| Requirement | Existing implementation / evidence | Gap or severity | Owner / correction | Acceptance condition |
|---|---|---|---|---|
| Auth, entitlement and lifecycle | API permission checks, module lifecycle guard, seed permissions, API and security smoke | PASS for tested admin/tenant/entity paths; broader role matrix remains limited | Analysis API/security | Unauthorized, inactive, wrong-entity and wrong-tenant requests fail closed |
| Request validation and idempotency | Server validation, request hash, concurrent PostgreSQL test, HTTP `202/409/400`, `X-Idempotency-Key` compatibility | PASS for authorized P2 cases; broader cursor/role matrix remains limited | Analysis API/source contract | Invalid entity/filter/party inputs are rejected before a job; concurrent duplicates produce one run |
| Durable job claiming | `SKIP LOCKED`, lease token, renewal, retry budget, cancellation, fenced publication | PASS for PostgreSQL stale-lease and retry-budget tests; process termination/recovery is not a chaos certification | Analysis Worker/repository/schema | Duplicate claims, stale leases, retry/permanent failures, shutdown recovery and cancellation are proven |
| Source completeness and financial truth | Bounded Subledger capability and deterministic seeded EGP result | PASS for seeded source watermark/metrics; synthetic dataset does not cover every currency/reversal fixture | Analysis/Subledger contract tests | Metrics reconcile to exact seeded source truth and unsupported history/branch is explicit |
| Immutable publication and reviews | Immutable result/evidence/review triggers, legal-entity review scope, optimistic version, HTTP review `204` | PASS for tested completed recommendation; full role matrix remains limited | Analysis repository/API | Cross-tenant/recommendation-scope review is denied; stale version is rejected |
| Frontend journey | Route, filters, explicit run, result/history/evidence/recommendation UI, real Playwright evidence | PASS 2/2 on real Vite/API/PostgreSQL/Worker stack; mobile/LTR and no-auto-run checks included | Subledger Analysis page + Playwright | Authorized journey, responsive RTL/LTR, denial, no-auto-run and review are captured and inspected |
| Operational mixed load | Corrected A–E harness, 240 requests/scenario, concurrency 8, 20,000 synthetic open items, two reordered repetitions, mixed reads plus safe application preview, overlap and resource proof | P99 is measured at 240 samples but local variance remains; local-only and not production certification | Performance harness/Worker evidence | Errors, latency, throughput, PostgreSQL and Worker contention/recovery are measured and labelled |
| Repository gates | Builds, focused tests and runtime acceptance recorded | Two pre-existing Subledger performance-fixture assertions remain outside Analysis ownership; Medium | Preserve and document unless regression is proven | P2 Analysis gates pass; unrelated failures remain separately classified |
| Documentation continuity | P2 evidence, worker reliability, mixed-load record, manifest and checksums | No open P2 documentation gap | Enterprise-analysis docs | Current evidence, limitations and checksums match the delivered scope |
