# EOE-P0-R1 Decision Register

| ID | Decision | Status | Rationale / consequence |
|---|---|---|---|
| EOE-D01 | Responsibility is separate from permission | Approved | Assignment never grants access; backend authorization remains authoritative. |
| EOE-D02 | Owner modules remain source of truth | Approved | Platform coordinates typed contracts/results and projections; it never queries or writes module tables. |
| EOE-D03 | One platform coordination path, not a second workflow engine | Approved | Reuse owner commands, Platform Approval, Outbox/Inbox, and Communication boundaries. |
| EOE-D04 | Notifications and actionable work are separate | Approved | Reading an alert cannot approve, post, close, or cancel a business resource. |
| EOE-D05 | Existing notification storage is extended additively | Approved direction | Preserve delivery evidence while adding occurrence, recipient/read, lease, and reconciliation semantics. |
| EOE-D06 | External channels stay behind Communication | Approved | First slice is durable in-app only; email/SMS/push are separately gated. |
| EOE-D07 | First implementation slice is Purchasing requisition approval + in-app My Work | Closed for P1 planning | Purchasing already owns requisition lifecycle and current approval command; this proves routing without inventing a stock threshold. |
| EOE-D08 | HR is optional for operational routing | Approved | Small companies use explicit setup; no fabricated manager hierarchy. |
| EOE-D09 | Unknown/ambiguous routing is a durable exception | Approved safety rule | Never broadcast or fall back to an administrator. |
| EOE-D10 | Analysis evidence must use current source truth | Closed as documentation correction | Stale P0 claims are superseded by current module/worker/source evidence. |
| EOE-D11 | Packs 30–32 remain deferred | Approved boundary | No subscription, marketplace, or shipping implementation is authorized. |
| EOE-D12 | Low-stock/replenishment is deferred | Closed for R1 | No authoritative metric, threshold owner, UOM, recovery, or pending-supply policy exists in current source. Do not implement a guessed policy. |
| EOE-D13 | First notification transport is durable in-app with bounded polling | Closed for R1 | It provides reliable user value without adding unmeasured realtime/session infrastructure. Polling never renews a session. |
| EOE-D14 | No new warehouse ACL in first slice | Closed for R1 | Existing branch/legal-entity authorization remains the access boundary; responsibility is not access. |
| EOE-D15 | Approval owner for first slice | Closed for R1 | Purchasing owns requisition state and `purchasing.request.approve` eligibility; Platform Approval coordinates request/delegation. No arbitrary assignee is invented. |

## Prerequisites before P1 implementation

1. Replace the platform approval unknown-owner `expenses.approve` default with a fail-closed registered-owner error.
2. Confirm the retention/privacy policy for historical notification and delivery evidence as an implementation decision within the existing additive schema.
3. Define an explicit Purchasing pool/claim policy only if product acceptance requires pooled work; current first slice may use eligible approvers without inventing a universal assignee table.

Ordinary implementation choices remain with the senior implementation owner. None of these prerequisites authorizes P1 implementation in this mission.
