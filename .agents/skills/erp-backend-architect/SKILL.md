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

## Execution workflow

Follow root `AGENTS.md` Section 12 for mission profiles, focused discovery, test selection, the canonical Development database policy, runtime/build reuse, and final evidence reconciliation. This skill provides backend architecture, ownership, security, data integrity, migration, and domain acceptance gates. It does not define a parallel execution workflow.

For a substantial multi-module mission, delegate only bounded independent review or implementation when available. Keep conflicting edits and shared-database mutations serialized. The lead owns integration and inspects all contributed work. Maintain the applicable existing checkpoint and record exact command, environment, source, result, and evidence when the mission requires durable resumption.

The Purchasing approval runner requires an explicit test filter and defaults to `-RuntimeMode Development`. Use `-Stage Backend`, `-Stage Browser`, or `-Stage Both` to select execution. Browser-only resumption requires a compatible successful backend attempt and uses configured local services. The `Disposable` mode requires an explicit `-IsolationPurpose` from the root-policy release cases. The full Purchasing approval scenario is rejected in Development mode because it requires clean approval tables and controls RabbitMQ lifecycle. Build reuse requires a matching source fingerprint and expected assembly. Preserve targeted-versus-full-gate distinctions and all backend acceptance requirements.

## Industry configuration security and ownership

For industry setup and profile APIs, derive visibility and every command's authority server-side from the latest verified signed entitlement snapshot and current entity-scoped authorization. Fail closed for stale, invalid, missing, or revoked authority, including direct API calls; a profile must never grant entitlement, permissions, or module activation. Do not expose unentitled industries as disabled or promotional catalog entries. Platform administration and customer commerce/entitlement purchasing are separate deferred capabilities. Persist and register each capability only through its real owning module's public contract; Platform may coordinate but cannot write owner-owned state. Apply the canonical Foundation rules in `docs/architecture/multi-industry/TODIR_INDUSTRY_FOUNDATION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.

## Authorization lifecycle and fencing acceptance rule

Tenant role-permission changes are privileged, versioned business decisions. Resolve the grantable set from the authenticated actor's effective permissions, require fresh MFA, lock and update one tenant-owned role in a transaction, reject system templates and administrative lockout, record before/after audit evidence, and invalidate affected sessions/security stamps atomically. Acceptance must exercise stale concurrent writes, an unauthorized tenant/membership, live cached-result revocation, and access restoration through the real session lifecycle; source inspection or direct role-table edits are not substitutes.

When revoking or expiring responsibility, prove how every pending owner request remains actionable or is explicitly resolved. Rebind to an eligible successor atomically where supported; otherwise reject the mutation while affected work exists with a recoverable business error. Permission revocation and membership offboarding must never be blocked by pending work; retain request history and provide authorized reassign/recovery. Fence Inbox completion and abandonment by claim generation, and prove it with PostgreSQL tests.

For an outbox event that follows an atomic responsibility rebind, treat an already-current pending binding as an idempotent success after validating the event's policy, owner, and resource version. Do not discard the event merely because the source transaction committed the rebind before the worker received it. Durable notification writers and readers must each verify current active responsibility and scoped permission; retain historical recipient/read rows while making them inaccessible after eligibility ends.

For consumers using Inbox leases, distinguish an already-processed message from a message whose lease is still active. A busy lease is not proof of completion: acknowledging that delivery can strand committed side effects after a worker crash. Keep generation fencing, retry or durably defer active-lease deliveries beyond lease expiry, and acknowledge only a confirmed completed claim. Prove this on the owning consumer's real broker/PostgreSQL path; generic Inbox store tests alone do not prove delivery recovery.

Responsibility assignment is not authorization: validate every selected active identity, membership, and required permission at the authoritative scoped transaction boundary, including direct API writes. Keep notification recipient eligibility validation and occurrence/recipient persistence under a transaction-scoped shared responsibility lock; policy changes use the corresponding exclusive lock. Inbox page/unread-count reads and mark-read mutations must acquire that same shared tenant/company scope lock before evaluating current recipient eligibility, so reassignment cannot race either visibility or read-state changes. Prove writer, reader, and policy lock ordering plus post-change access with real PostgreSQL concurrency tests.

For authenticated session-context APIs, return the active membership explicitly from the authenticated membership claim whenever frontend query keys or commands are membership-scoped. Do not make clients infer the active membership from an unprovided membership list or substitute identity IDs for membership IDs. Add a real API contract assertion for the active membership and exercise a membership-scoped UI query in the authenticated browser flow.

For resumable real-stack acceptance, persist each attempt's command/filter, runtime mode and isolation purpose, start/end times, exit code, stdout/stderr, and cleanup outcome before recording PASS. A resume must reference an existing run whose test ID, filter, runtime mode, isolation purpose, and readable result/history match; reject missing or mismatched resume state before provisioning resources. Keep prior failures and later passes in append-only attempt history. PASS requires the test process exit code and verified cleanup, never a migration log or partial console output. Start long-lived services as directly owned processes when the runner must guarantee process-tree termination.

When acceptance starts a shared API/Worker host, inspect health and error output from every hosted background service, not only the service exercised by the filtered test. A passing Purchasing test does not establish Support, CRM, or other worker health; classify each error by the service's module owner and preserve unrelated defects as explicit blockers rather than hiding them or changing their permissions from the acceptance fixture.

## Real broker recovery and representative query evidence

For active Inbox-lease crash acceptance, stop the owning live consumer after its committed lease and before the side effect; preserve the lease, wait for its real expiry, assert RabbitMQ redelivery flag and stable message ID, then prove one committed effect after recovery. For performance acceptance, collect percentiles and per-sample command counts at the 500+ workload for every declared endpoint budget, and capture `EXPLAIN (ANALYZE, BUFFERS)` for the same tenant/entity/authorization-filtered queries. A separate query plan or one favorable sample is not equivalent evidence.

Acceptance fixtures that create or join dynamically routed resources must retain the actual IDs returned by those operations and use them for both assertions and ownership-scoped cleanup. Never clean up through a seeded default ID when the test mutated a different resource; verify temporary membership, role, and owner facts are restored or removed before reporting the run.
