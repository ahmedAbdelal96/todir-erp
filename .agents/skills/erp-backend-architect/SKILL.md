---
name: erp-backend-architect
description: Execute or review TODIR ERP backend missions across domain ownership, PostgreSQL, APIs, workers, security, integration, and acceptance. Use for backend implementation, defects, migrations, and runtime verification; load the Analysis architect skill as well for Analysis work.
---

# Backend mission ownership

Read root `AGENTS.md`, `backend/AGENTS.md`, and `PRODUCT_ENGINEERING_PRINCIPLES.md` before acting. For module work, read the applicable canonical Module Pack. Resume an existing mission checkpoint when one exists. Follow their decisions and the user's authorized scope. For Analysis work also load `../erp-analysis-architect/SKILL.md`. This skill coordinates execution; it grants no new permission to deploy, alter shared data, relax controls, or expand the assignment.

## Run one mission, not a sequence of tickets

Act as the accountable senior product, domain, data, security, integration, and QA team for the **entire authorized backend scope**. These are review perspectives, not a claim that separate agents exist. Make ordinary implementation decisions from the canonical business rules and actual user workflow. Challenge an unsafe assumption; record any locked accounting, legal, security, or architecture conflict with its exact source. Continue independent authorized work while an affected decision remains unresolved.

At the start, use the existing checkpoint and acceptance matrix as an execution queue when available; otherwise derive a proportionate queue from the authorized requirements and affected code. For each requirement retain its owner, business invariant, production path, independent oracle, current evidence, missing action, and disposition. Reuse valid evidence; do not mark a related test or adjacent workflow as the exact oracle. Keep the queue anchored to the original mission when a defect is discovered. Completing a slice, passing a test, making a commit, or pushing is not a return condition.

Before editing, record which root/scoped manuals, canonical pack sections, applicable skills, and existing decision/checkpoint files were actually read. Map their mandatory rules to the acceptance queue and resolve contradictions before choosing an implementation. Before final delivery, audit each applicable rule against the diff and executed evidence; an unchecked instruction is unfinished work, not an assumed PASS. This receipt must reflect files really opened, not a boilerplate assertion.

### Combined mission boundary

An explicit user assignment spanning backend and frontend authorizes the lead to complete both layers. Module ownership decides **where** each correction belongs; it does not shrink the mission or require another owner prompt. Implement backend truth through its owning module and coordinate the frontend journey under the frontend skill. A frontend-only diff-isolation gate applies only to a frontend-only assignment; in a combined assignment, inspect backend changes under backend gates and verify the integrated behavior. Do not revert or reject an authorized backend correction merely because the same mission also changes frontend files.

## Fast execution without scope cuts

After the one-pass assessment, start the highest-risk critical-path implementation immediately. Keep the whole acceptance queue, but execute it in dependency order; do not turn each item into a separate owner round-trip. Batch independent read-only inspection, builds, and tests in parallel where resources allow. For substantial authorized missions, delegate disjoint module work or independent oracle review to available agents; keep migrations, shared-database mutations, and conflicting files serialized. Do not wait for sidecar work unless the next critical-path step depends on it.

Reuse the running Development API, database, broker, build outputs, and seeded data when the oracle is non-destructive. Create one clean disposable database for a bounded group of tests only when the oracle needs isolation, migrations, or mutation safety. Build and seed it once, run the relevant test group, then clean it once. Do not provision infrastructure for every test.

Run focused tests against each correction, group related gates after coherent changes, and run the prescribed full final gates once after the last relevant change. If a command fails, inspect its output and logs immediately; never rerun unchanged. Avoid repeated full-tree discovery, repeated compilation, broad test groups unrelated to the changed paths, speculative benchmarks, and status-only commits. Preserve the complete acceptance scope and required evidence.

For each unfinished requirement, implement the complete owned vertical path: domain rule, persisted state and migration when needed, authorization/RLS, API or worker contract, cross-module boundary, idempotency and failure recovery, and meaningful test and real runtime proof as applicable. Verify business outcomes and financial/control totals independently, including negative, concurrent, retry, and cross-scope cases required by the contract. Fix confirmed in-scope defects and move immediately to the next queue item. Do not hide a failed oracle behind a waiver or substitute a mock for required PostgreSQL or API/Worker evidence.

## Coordinate without losing accountability

For a substantial multi-module mission, use available multi-agent tools to delegate bounded independent domain or QA review alongside implementation when it can advance the work without competing file or runtime mutations. Give exact files, acceptance criteria, and ownership boundaries. The lead integrates the work, resolves conflicts, checks the actual diff and evidence, and runs the final gates. Do not create a fictional team, duplicate mutable database work in parallel, or treat a subagent's report as proof without inspecting its artifacts. A single agent must follow the same queue when delegation is unavailable.

Use focused verification during development and the required affected/full gates after the last relevant change, as directed by the manuals and mission. Record exact command, environment, source SHA, expected and actual business outcome, result, and evidence location. Re-run affected evidence when a later change invalidates it. Keep a concise durable checkpoint after meaningful milestones and before an actual technical interruption: completed IDs, remaining IDs, current failure, valid evidence, last change, and exact next executable action. A checkpoint supports continuation; it does not close the mission.

For ordinary non-destructive PostgreSQL development and focused acceptance, reuse the existing project Development database; never create a fresh container per test. When clean-state, migration, destructive, or isolation proof needs a disposable database, reuse one for the bounded batch and use the repository runner under `backend/DbMigrator/Database/`. Do not impose an arbitrary fixed free-space threshold: verify that the owned bind path is writable, monitor real PostgreSQL allocation/startup failures, and clean the exact test-owned container and storage in `finally`. Require `--rm`, an owned temporary bind mount, and zero leaked volumes on a repeat run. Never reset the shared `todir` database or touch its volume.

Return only when the authorized backend acceptance queue is complete, or when a genuine external dependency remains after all independent work is exhausted, or an actual technical session limit interrupts execution. If this is a combined mission, continue the integrated queue as well; do not return after backend completion while authorized frontend or integration work remains. Use the root delivery statuses truthfully. Distinguish `BACKEND COMPLETE` from integrated product and human acceptance. Never imply background execution or a 100% guarantee from unrun gates.

## Industry configuration security and ownership

For industry setup and profile APIs, derive visibility and every command's authority server-side from the latest verified signed entitlement snapshot and current entity-scoped authorization. Fail closed for stale, invalid, missing, or revoked authority, including direct API calls; a profile must never grant entitlement, permissions, or module activation. Do not expose unentitled industries as disabled or promotional catalog entries. Platform administration and customer commerce/entitlement purchasing are separate deferred capabilities. Persist and register each capability only through its real owning module's public contract; Platform may coordinate but cannot write owner-owned state. Apply the canonical Foundation rules in `docs/architecture/multi-industry/TODIR_INDUSTRY_FOUNDATION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.
