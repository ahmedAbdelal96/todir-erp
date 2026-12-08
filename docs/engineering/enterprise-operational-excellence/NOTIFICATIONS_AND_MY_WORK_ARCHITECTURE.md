# EOE-P0 Notifications and My Work Architecture

## Current state

`platform.notification` and `platform.notification_delivery` provide durable dispatch records, tenant RLS, claim state, attempts, and delivery evidence. `NotificationDispatcher` and the Expenses/Projects consumers prove a narrow producer path. Platform approvals provide request/decision/delegation state. These are useful seams, but they are not a unified user-facing inbox.

Current gaps include untyped recipient strings, a new UUID per enqueue, no semantic occurrence deduplication, no per-recipient read/ack state, no user query/count API, no stale `Sending` lease recovery, and no complete `Unknown` outcome in the notification store. Approval records also do not form a cross-module work-item queue with claim, pool, due date, or permitted-action metadata.

## Distinct concepts

- **Notification:** an informational or alert intent delivered through one or more channels. Reading it does not authorize an action.
- **Work item:** an actionable projection owned by a module, with an explicit action contract and current resource/policy version.
- **Approval:** a governed decision on an owner resource and version. It may produce work and notifications but remains subject to owner-module invariants.
- **Dashboard/analysis:** a read model or insight. It must not masquerade as actionable work without an owner action contract.

## Target contracts

### Notification intent

The conceptual contract includes tenant/entity/branch scope, owner module and typed resource reference, semantic occurrence key, actor, event type/version, policy/template version, typed recipient reference, channels, minimal localized payload, deduplication key, created/expiry times, and audit correlation. Recipient read/ack state is a separate projection. Delivery attempts record provider-independent status including `Unknown`, retry metadata, and provider operation reference. Existing tables can be migrated additively; no destructive replacement is authorized by P0.

### Work item

The conceptual contract includes owner module/resource reference, work type, current resource version, policy version, title and safe summary, priority/due date, assignment kind, claim lease, permitted action identifiers, state, and a deep-link descriptor. The owner adapter supplies current state and validates every action. A stale, revoked, or out-of-scope item becomes non-actionable with an explainable state.

### User surfaces

The future API may expose bounded notification and work queries under platform routes, but P0 does not implement them. The UI must provide empty, loading, error, stale, and permission-denied states; Arabic market terminology; RTL; mobile-safe cards; explicit action confirmation; and no technical IDs. A notification click must not bypass owner authorization.

## Processing and reliability

The owner transaction emits an outbox event with a semantic occurrence identity. A worker consumes it through Inbox guarantees, resolves recipients through the responsibility contract, and creates idempotent notification/work projections. Claims use a lease, fencing token, or equivalent stale-claim recovery. Retryable failures use bounded backoff; non-retryable failures are terminal with operator visibility; uncertain external outcomes remain `Unknown` and are reconciled rather than blindly duplicated.

External email/SMS/push stays behind the approved Communication boundary. Credentials, provider payloads, and provider-specific retry logic do not move into business modules. In-app state remains tenant-scoped and auditable.

## Security and performance

Every query is tenant-scoped and permission-filtered server-side. Entity/branch/resource scope comes from owner capabilities, never from client-selected filters. List endpoints are paginated and bounded; indexes cover tenant, recipient, state, created time, due time, and semantic occurrence. Payloads contain minimal business data and no secrets. Revalidation prevents stale work from becoming a privilege-escalation path.

## Migration approach

1. Add typed producer/owner adapter contracts and semantic occurrence keys while retaining existing notification storage.
2. Add recipient/read/work projections and reconciliation metrics; backfill only from authoritative events or explicitly classify historical rows as non-actionable.
3. Migrate one vertical slice, prove duplicate/retry/lease/isolation behavior, then expand producers.

The first implementation mission defines the exact Inventory/Purchasing boundary and remains unexecuted during EOE-P0.

