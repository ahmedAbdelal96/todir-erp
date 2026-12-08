# EOE-P1 First Implementation Mission Specification

**Execution status:** specified only; not started by EOE-P0-R1.  
**Title:** Responsibility-aware Purchasing purchase-requisition approval + durable in-app Notification/My Work.

## Objective

Prove one production-grade vertical slice connecting an existing owner module, Platform Approval, responsibility resolution, durable in-app notification state, owner-derived My Work, Arabic RTL UX, seed scenarios, and fresh real-stack verification. The slice must surface missing or ambiguous routing without granting access or broadcasting sensitive data.

## Why this slice

Purchasing already owns purchase-requisition lifecycle and has a typed Platform Approval integration with resource/version checks, requester separation, and delegation. Current Inventory, Catalog, Purchasing, and Planning source does not contain an authoritative low-stock threshold/replenishment policy. Adding low-stock now would invent a business metric, UOM, recovery rule, and pending-supply semantics. Inventory receipt/transfer remains a concurrent owner mission and is not duplicated here.

## Preconditions

1. Replace the platform approval unknown-owner fallback to `expenses.approve` with a fail-closed registered-owner error.
2. Reconcile the approved retention/privacy rule using existing platform policy.
3. Preserve `4d98df82` OpenAPI correction; do not change endpoint behavior for this mission.
4. Use canonical Development Seed and a disposable PostgreSQL/RabbitMQ runtime. No live provider credentials.

## In scope

1. A typed Purchasing responsibility/work adapter for `purchase_requisition`, trusted legal-entity/branch scope, current resource version, policy version, safe summary, permitted action, and owner destination.
2. Platform coordination for semantic occurrence, typed membership recipient, recipient/read state, durable in-app notification, and bounded owner-derived work query. No direct Purchasing-table query from Platform.
3. Existing Purchasing commands for submit/approve/reject remain authoritative. Work action revalidates permission, delegation, requester separation, lifecycle state, expected resource version, and policy version at action time.
4. Safe routing for configured individual, eligible pool, effective delegation, no owner, ambiguous exclusive owner, revoked membership, and changed scope. No administrator/broadcast fallback.
5. Seed scenarios: configured approver, pooled eligible approvers, no route, ambiguous route, revoked assignment, duplicate/redelivered event, stale resource version, requester self-approval, and completed decision.
6. Dedicated Arabic-first, RTL-safe My Work list and approval detail route; no inline form on a list. The UI must include loading, populated, empty, error, stale, unauthorized, and routing-exception states; LTR English remains supported.
7. Focused unit/integration/API/browser tests, isolation probes, retry/recovery tests, and final evidence inspection after the last change.

## Explicit exclusions

Inventory low-stock/replenishment, new warehouse ACL, automatic purchase orders, universal workflow designer, external email/SMS/WhatsApp/push, realtime transport, native mobile, global search, subscriptions, marketplace, shipping, broad Analysis redesign, second HR hierarchy, and P2–P7 expansion. P0-R1 does not execute this specification.

## Ownership and persistence contract

- **Purchasing:** source of truth for requisition lifecycle, requester, lines/amounts, legal entity, approval binding, and final state.
- **Platform Approval:** request/decision/delegation coordination keyed by owner module, entity type/id, policy version, and resource version; no generic owner fallback.
- **Platform Notification/My Work:** durable intent, semantic occurrence, typed recipient/read projection, bounded work projection or owner query, claim/lease metadata if pooled work is enabled, and audit correlation. It is never the source of requisition truth.
- **Communication:** unchanged boundary for future external channels.

Required idempotency identity is at least tenant + owner + resource + semantic occurrence + policy version + recipient membership. Repeated outbox delivery and worker retry must not create duplicate logical records. Claims require lease/fencing or equivalent stale-claim protection. Additive migrations preserve existing delivery evidence and are forward/upgrade safe; no baseline rewrite or destructive backfill.

## API and lifecycle expectations

Use existing Purchasing route conventions for list/detail/approve/reject; do not invent a parallel transport. Add only a bounded work/notification read contract if the existing platform surface cannot support the journey. Payloads contain opaque IDs, safe labels, scope, current version, permitted action identifiers, and stable problem details; never SQL/table names, stack traces, or raw event payloads.

Lifecycle: requisition submitted → approval requested → eligible work/notification created → user opens detail → owner authorization/version/policy revalidated → approve/reject command executes once → work becomes non-actionable → notification may remain read/unread independently → audit timeline records actor, policy/resource version and result. Cancellation, reassignment, expiry, and stale state must be explicit.

## UX pre-code card

- User: purchasing approver and operations administrator.
- Job: understand why a requisition needs a decision and complete it safely.
- Primary action: open work item, review source context, approve or reject through the owner command.
- Required context: requisition title/number, requester, entity/branch, reason/summary, amount where authorized, due/priority, current status, next action.
- Safe defaults: in-app only, server-resolved scope, no technical identifiers, no inline list/form collision.
- Arabic: `طلب شراء` for requisition, `أمر شراء` only for purchase order, `إرسال للاعتماد`, `اعتماد`, and `رفض` in the correct owner context.
- Responsive/accessibility: Oxford Navy shell `#102a43`, slate canvas `#f0f4f8`, crisp white bordered cards, RTL, keyboard focus, mobile-safe cards, visible refresh/stale state, no horizontal overflow.

## Initial budgets (proposed, not measured)

On representative 500-item data: unread count p95 ≤ 500 ms, work list p95 ≤ 1.5 s with bounded page, approval action p95 ≤ 2 s excluding network, and one primary queue-to-source action within two user actions. Capture query plans, p50/p95/p99, error rate, and worker recovery lag; do not claim these budgets until measured.

## Completion gates

P1 is complete only when applicable R01–R14, R16, and R18 checks pass with fresh real PostgreSQL/API/browser evidence after the last relevant change; seed scenarios are reproducible; Arabic/RTL and responsive Product/UX self-review finds no in-scope defect; and the unknown-owner approval fallback is fail-closed. This mission must not be reported as `MODULE COMPLETE` for Purchasing, Inventory, or Platform.
