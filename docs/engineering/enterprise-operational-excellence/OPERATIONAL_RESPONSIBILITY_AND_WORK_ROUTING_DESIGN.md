# EOE-P0 Operational Responsibility and Work Routing Design

## Governing decision

Responsibility is business accountability, not permission. Identity authenticates, membership identifies a tenant person, roles and scopes authorize, and a responsibility assignment answers “who should act or be informed?” An assignment must never grant access. Every action revalidates authorization, tenant, legal entity, branch/resource scope, policy version, and resource version.

## Source precedence

1. Explicit owner on the resource, such as a support case, project task, or configured buyer.
2. Owner-module responsibility for the resource and event, with typed scope.
3. Effective-dated policy approver or team pool within the same tenant/entity/branch.
4. Verified HR manager only where the HR relationship is active and the workflow explicitly permits it.
5. No implicit administrator, job-title inference, permission broadcast, or cross-entity fallback.

An unresolved or ambiguous route becomes a durable routing exception visible to an authorized administrator. It is not silently broadcast and does not fabricate an owner.

## Contract shape

The future contract should carry a stable responsibility key, owner module, typed resource reference, scope (`tenant`, `legal_entity`, `branch`, or owner-defined resource), assignee kind (`membership`, `team`, or `pool`), primary/backup/escalation semantics, effective dates, priority, policy version, and audit actor. The contract must reject free-text recipients and arbitrary event expressions.

Resolution is deterministic: filter by tenant and trusted resource scope, discard inactive/effective-dated assignments, verify current permission, deduplicate one membership reached by multiple paths, and fail closed on an exclusive ambiguity. A pool may legitimately contain several eligible members. Revalidation happens before display, deep-link, notification delivery, claim, and decision.

## Inventory and Purchasing scenarios

- **Inventory receipt:** the Inventory owner resolves the warehouse/receipt responsibility from the trusted warehouse and legal-entity context. Branchless warehouses remain legal-entity scoped; the browser cannot supply a substitute branch. Receipt completion remains owned by Inventory and its stock/financial invariants.
- **Low-stock signal:** the Inventory owner determines the metric and threshold source; the route points to a replenishment owner or configured team. It does not infer a recipient from every user who can read stock.
- **Purchasing requisition:** Purchasing owns the requisition lifecycle and approval policy. A responsibility adapter resolves the eligible buyer/approver and sends a work item that carries the requisition resource version and policy version. Finance or HR data is consumed through approved capabilities only.
- **Transfer/revocation:** after warehouse, branch, membership, or assignment changes, pending work is re-evaluated. Unauthorized users lose actionable access while protected audit evidence remains.

## Architecture boundary

Owner modules remain the source of truth. Each owner exposes a typed responsibility/work adapter; the platform coordinates a catalogue, routing result, notification intent, and work projection only where the contract requires it. The platform must not query module tables or recreate module state. A durable projection may be retried and rebuilt from owner events, but it cannot become the source of stock, purchasing, or approval truth.

The first implementation should use one Inventory event and one Purchasing event to prove the contract. It should not create a universal workflow designer, a second HR hierarchy, or a generic table that bypasses owner modules.

## Required invariants

- tenant context is mandatory; missing context denies access;
- legal-entity and branch scope come from trusted owner data;
- assignment never changes authorization;
- every action includes and validates an owner resource version;
- policy and assignment changes are effective-dated and auditable;
- no recipient produces a visible routing exception, not a broadcast;
- external delivery receives minimal content and is never treated as permission;
- retry and duplicate delivery are safe through semantic occurrence identity.

