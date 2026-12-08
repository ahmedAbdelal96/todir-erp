# EOE-P0-R1 Notifications and My Work Architecture

## Decision

The first slice uses durable in-app notifications and a bounded, owner-derived My Work view. Email, SMS, WhatsApp, native push, SSE/WebSocket realtime, and a universal task table are deferred. Polling may refresh bounded unread/list queries on visibility or a modest interval; it never renews a session and stops on sign-out, expiry, or tenant/entity context change.

## Current state and boundary

`platform.notification` and `platform.notification_delivery` provide durable dispatch records, tenant RLS, claim state, attempts, and delivery evidence. `NotificationDispatcher` and Expenses/Projects consumers prove a narrow producer path. Platform Approval provides request, decision, and delegation state. None is yet a unified user inbox or cross-module work queue.

Owner modules remain the source of business truth. Platform code must not query Purchasing, Inventory, HR, or other module tables directly. A registered owner adapter returns typed work and resolves current state; the owner command performs the mutation. A projection can be rebuilt and reconciled, but cannot authorize an action.

## Distinct concepts

- **Notification:** information or a reminder. Read/acknowledge does not authorize or complete work.
- **Work item:** current actionable projection with owner, resource/policy version, assignment kind, safe summary, and permitted action identifiers.
- **Approval:** an owner-resource decision governed by Platform Approval and owner invariants.
- **Dashboard/analysis:** a bounded read model, never actionable without an owner action contract.

## First-slice contract

Purchasing owns `purchase_requisition` state and exposes a typed adapter for the current requisition reference, safe title/summary, resource version, legal-entity scope, pending approval state, permitted owner action, and current destination. Platform Approval stores request/decision/delegation semantics. Notification stores a semantic occurrence key, typed membership recipient, localized minimal payload, read state, expiry, and correlation. A work read revalidates current owner state and authorization before returning actionable metadata; a decision calls the existing Purchasing command and passes expected resource/policy versions.

The first slice may query owner capability per bounded page. A durable work projection is justified only if measured volume/freshness requires it; if added, it must carry source version and reconciliation status. No generic task row may become a second requisition lifecycle.

## Processing and reliability

1. Owner transaction commits the requisition/approval change and emits an outbox event with a stable semantic occurrence identity.
2. Worker consumes through Inbox guarantees, resolves recipients via the owner responsibility adapter, and idempotently creates notification/work state.
3. Recipient delivery/read state is separate from the intent and from business completion.
4. Claims use lease plus fencing or an equivalent stale-claim guard. Retryable failures use bounded backoff; permanent failures are visible to authorized operators; uncertain external outcomes remain `Unknown` and are reconciled.
5. A repeated event or worker redelivery cannot create a second logical notification for the same tenant, owner, occurrence, recipient, and policy version.

In-app persistence is available from the committed database state; no external sender is needed for the first slice. External delivery remains behind Communication and receives minimal content only.

## Retention and privacy boundary

R1 does not choose a country/legal retention period. The implementation must retain the audit correlation, actor, owner/resource reference, policy version, decision, and delivery outcome according to the existing platform audit/retention policy; it must not backfill or delete historical notification records speculatively. User preferences may silence optional informational channels, but cannot silence mandatory approval/security work. PII and sensitive payloads are minimized and never embedded in external previews by default.

## UX contract

The bell/center, if introduced in P1, is an entry point to a dedicated notification surface, not an inline form. My Work is a dedicated route with tabs/filters for `assigned to me`, `available to my team`, and `overdue` only where authorized. Each row shows safe business title, source module, scope, reason, due/priority, status, and one obvious next action. Source navigation checks authorization again. Loading, empty, error, stale, unauthorized, and populated states are distinct; Arabic uses enterprise glossary terms and RTL-safe `BdiText`; mobile cards do not overflow. Team items are labeled available/claimable until claimed and are not presented as personal assignments.

## Current gaps

Typed recipients, semantic occurrence constraints, recipient/read API, stale Sending recovery, Unknown reconciliation, bounded user query, claim policy, and authenticated browser proof remain unimplemented. These are P1/P2 work, not evidence to be claimed from the current tables.
