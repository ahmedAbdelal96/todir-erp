# EOE-P0-R1 Operational Responsibility and Work Routing Design

## Governing decision

Responsibility is business accountability, not permission. Identity authenticates, membership identifies a tenant person, roles/scopes authorize, and an assignment answers “who should act or be informed?” Every display, deep-link, notification, claim, and action revalidates tenant, legal entity, branch/resource scope, current permission, policy version, and owner resource version.

## Ownership and precedence

Keep business facts in their owner modules. Existing evidence includes CRM opportunity owners/teams, Projects task/team assignment, Support case owner/inbox, Service work-order assignment, Purchasing requisition creator/approver, and Inventory warehouse legal-entity/branch context. Inventory warehouse responsibility is not currently a warehouse ACL and must not be invented as one.

Routing precedence is deterministic:

1. explicit owner on the resource;
2. resource-specific typed responsibility;
3. branch/entity responsibility;
4. eligible policy approver within trusted scope;
5. effective backup/delegate;
6. no route → durable configuration exception visible only to authorized administrators.

More-specific rules override defaults only within their authorized scope. An exclusive tie is an ambiguity exception; a pool may contain several eligible members. Multiple matching paths deduplicate by `(tenant, membership, occurrence, work type, resource)`, so one member receives one semantic occurrence.

## Contract shape

The coordination contract carries responsibility key, owner module, typed resource reference, trusted scope, assignee kind (`membership`, `team`, or `pool`), primary/backup/escalation semantics, effective dates, policy version, and audit actor. It rejects free-text recipients and arbitrary event expressions. Owner adapters validate resource existence/scope and return typed routing results; the platform does not read owner tables directly.

Assignment never grants permission. A revoked/offboarded member loses actionable work while protected audit history remains. A branchless warehouse remains legal-entity scoped. No administrator/broadcast fallback and no cross-entity escalation are allowed.

## First implementation boundary

P1 uses Purchasing requisition approval only. Purchasing owns requisition lifecycle and the command `DecideRequisitionAsync`; the current eligible decision permission is `purchasing.request.approve` on the trusted legal entity or a valid scoped delegation. Platform Approval coordinates request/decision records but does not choose a generic assignee. The platform approval unknown-owner default to `expenses.approve` is a pre-P1 fail-closed correction prerequisite.

Inventory receipt/transfer remains an existing owner capability under the concurrent Inventory mission. Low-stock/replenishment is deferred because no authoritative threshold, metric, UOM, recovery, or pending-supply policy was found.

### P1-01 implementation reconciliation — 2026-12-16

The live source now persists effective-dated `Individual` and `Pool` assignment versions in Platform, with tenant/legal-entity ownership, active membership validation, candidate permission explanation, expected-version concurrency, append-only actor/reason history, and revoke/reassignment APIs. The Development Seed gives Atlas an eligible pool and Delta an individual assignee. Assignment still grants no permission. Purchasing settings authorization is required to configure; actual work and decisions independently require `purchasing.request.read` and `purchasing.request.approve` as appropriate.

Submission snapshots the current policy version while holding the same scoped transaction lock used by responsibility mutations. Immediate reassignment rebinds pending Platform approval requests to the new current policy version and records the affected count in audit state. Decision-time checks fail closed for missing/ambiguous/corrupt cardinality, inactive identity/membership, missing permission, expired delegation, requester self-approval, and stale policy snapshot. My Work obtains eligible approval references through a Platform capability, then asks Purchasing to verify owner state and resource version; no Platform path reads Purchasing persistence.

The code path currently supports tenant/legal-entity responsibility because Purchasing requisitions have no authoritative branch scope. Current API/PostgreSQL/RabbitMQ Worker acceptance proves a real requisition can recover after policy expiration: authorized settings show the pending-unrouted count, saving an eligible successor rebinds pending approvals and emits a route event, the former assignee loses notification access, and the successor receives work and can decide. The Worker accepts an already-committed matching policy binding as idempotent success. Future-effective activation boundaries, ambiguity, permission-only revocation, suspended membership, concurrent revoke/reassignment, upgrade, and real-browser acceptance remain unverified. The recovery view lists an authorized count and routes all affected work through the existing assignment configuration; it does not expose owner identifiers or create a generic task queue.

## Setup and UX specification

### Responsibility setup

- Entry point: authorized Company Settings → Responsibilities, a dedicated route; no mixed list/form screen.
- List view: filter by module, responsibility key, legal entity, branch, status, and effective date; show business labels, not internal IDs.
- Create/edit: explicit primary action opens a focused dialog for a small assignment or a dedicated workspace for bulk assignment. Required fields are business concepts: duty, scope, person/team, effective start, optional end, and backup where policy permits.
- Validation: inactive membership, mismatched entity/branch, overlapping exclusive assignments, missing owner key, and unauthorized scope are blocking errors with plain Arabic/English recovery copy.
- Review: show “assignment does not grant access” and a link to existing permission administration; never silently change roles.

### Warehouse and non-HR setup

Warehouse responsibility is configured only when an owner workflow requires it, using trusted warehouse/entity context. It does not create a new warehouse permission scope. If HR is absent, an authorized administrator may assign an eligible membership/team directly; no manager relationship is fabricated. If a manager relationship is used, effective dates and suspension/offboarding are enforced.

### Missing or ambiguous routing

The user sees a safe “Needs setup” state with business resource, scope, and next setup action. They do not see another person’s private contact details, raw IDs, or a broadcast. Authorized administrators see the routing exception, matched candidates/count, policy version, and audit trail; ordinary users see only the non-actionable reason.

### Work and approval review

My Work is a dedicated queue with `assigned to me`, `available to my team`, and `overdue` views where authorized. Approval detail shows source document, reason, scope, requester, amount/summary as permitted, current status, and one primary action. Approve/reject requires an explicit confirmation where the owner policy requires it. A stale, revoked, or already-decided item becomes a clear non-actionable state and offers safe refresh/source navigation.

All states are specified: loading skeleton, populated list, empty (“لا توجد أعمال مستحقة”), error with retry, stale/refresh banner, unauthorized/no-access, and routing exception. Arabic is RTL-first with enterprise vocabulary; English remains LTR-safe. Desktop and mobile preserve focus order, visible keyboard focus, touch target size, no horizontal overflow, and no technical leakage.

## Required invariants

- missing tenant context denies access;
- owner data, not browser filters, supplies entity/branch/resource scope;
- assignment never changes authorization;
- every owner action validates current resource and policy version;
- effective dates and policy changes are auditable;
- no recipient becomes no visible broadcast;
- external delivery is minimal and never permission;
- retries and duplicate events are safe through semantic occurrence identity.
