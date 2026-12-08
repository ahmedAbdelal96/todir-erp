# EOE-P1 First Implementation Mission Specification

**Execution status:** specified only; not started by EOE-P0.  
**Proposed title:** Responsibility-aware Inventory receipt / low-stock work and Purchasing requisition notification slice.

## Objective

Prove the smallest production-grade vertical slice that connects an owner module, responsibility routing, actionable work, in-app notification semantics, approval integrity, seed data, Arabic RTL UX, and real-stack verification. The slice must make missing or ambiguous routing visible without granting access or broadcasting sensitive data.

## In scope

1. Reconcile and correct the Inventory OpenAPI contract before frontend handoff.
2. Define typed responsibility resolution contracts owned by Inventory and Purchasing, with explicit tenant/legal-entity/branch/resource scope and effective dates.
3. Route one Inventory low-stock signal and one Purchasing requisition approval through owner adapters.
4. Add additive semantic occurrence/dedupe, recipient/read state, claim lease/recovery, retry, and Unknown handling for in-app notifications.
5. Expose a bounded My Work query and owner-validated action for the two work types. No direct module-table access from platform code.
6. Preserve existing approval/version/delegation invariants and revalidate before action.
7. Add canonical Development Seed scenarios: configured owner, pooled owner, no owner, ambiguous owner, revoked assignment, redelivered event, and stale resource version.
8. Deliver Arabic RTL list/detail/action UX with loading, empty, error, stale, and permission-denied states; no mixed list/form screen.
9. Run focused unit/integration tests, full affected gates, authenticated real PostgreSQL/API/browser journeys, isolation probes, and inspect fresh evidence after the last change.

## Explicit exclusions

Global search, universal workflow design, external channels, provider migration, native mobile, subscriptions, marketplace, shipping, broad Analysis redesign, a second HR hierarchy, and any P2–P7 expansion are excluded. P0 itself does not execute this specification.

## API and persistence contract expectations

Contracts should use typed resource references, opaque IDs in API payloads, stable problem details, pagination bounds, idempotency keys, current resource/policy versions, and explicit action identifiers. Additive migrations must preserve current notification delivery evidence and keep RLS/timing policy. The exact route names are implementation decisions after the existing API conventions are reconciled; do not invent a parallel transport layer.

## Product and UX pre-code card

- User: warehouse/replenishment operator, purchasing approver, and operations administrator.
- Job: know what requires action, why it is assigned, and complete it safely.
- Primary action: open the work item and take the owner-approved action.
- Required context: resource, scope, reason, due/priority, current status, and next action.
- Safe defaults: in-app only, server-resolved scope, explicit owner setup.
- Failure states: no owner, ambiguous owner, stale item, denied action, delivery failure, and unavailable network.
- Arabic vocabulary: `مخزون منخفض`, `أمر شراء` where applicable, `إرسال للاعتماد`, `اعتماد`, `ترحيل` only when the owner workflow actually posts.
- Acceptance: no technical identifiers, no list/form collision, high-contrast shell, RTL, responsive cards, and clear recovery.

## Completion gates

P1 is complete only when R01–R14 and R18 applicable checks pass with fresh real-stack evidence, the Inventory OpenAPI drift is corrected, seed scenarios are reproducible, and Product/UX self-review finds no in-scope defect. This mission must not be marked `MODULE COMPLETE` for Inventory or Purchasing; it is a cross-cutting vertical slice.

