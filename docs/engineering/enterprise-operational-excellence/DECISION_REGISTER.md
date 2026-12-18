# EOE Decision Register — current decisions

| ID | Decision | Status | Rationale / consequence |
|---|---|---|---|
| EOE-D01 | Responsibility is separate from permission | Approved | Assignment never grants access; backend authorization remains authoritative. |
| EOE-D02 | Owner modules remain source of truth | Approved | Platform coordinates typed contracts/results and projections; it never queries or writes module tables. |
| EOE-D03 | One platform coordination path, not a second workflow engine | Approved | Reuse owner commands, Platform Approval, Outbox/Inbox, and Communication boundaries. |
| EOE-D04 | Notifications and actionable work are separate | Approved | Reading an alert cannot approve, post, close, or cancel a business resource. |
| EOE-D05 | Existing notification storage is extended additively | Approved direction | Preserve delivery evidence while adding occurrence, recipient/read, lease, and reconciliation semantics. |
| EOE-D06 | External channels stay behind Communication | Approved | First slice is durable in-app only; email/SMS/push are separately gated. |
| EOE-D07 | First implementation slice is Purchasing requisition approval + in-app My Work | P1-01 authorized; implementation in progress | Purchasing owns requisition lifecycle and decision commands; the first runtime slices correct transaction/authorization integrity before adding routing, notifications, and My Work. |
| EOE-D08 | HR is optional for operational routing | Approved | Small companies use explicit setup; no fabricated manager hierarchy. |
| EOE-D09 | Unknown/ambiguous routing is a durable exception | Approved safety rule | Never broadcast or fall back to an administrator. |
| EOE-D10 | Analysis evidence must use current source truth | Closed as documentation correction | Stale P0 claims are superseded by current module/worker/source evidence. |
| EOE-D11 | Packs 30–32 remain deferred | Approved boundary | No subscription, marketplace, or shipping implementation is authorized. |
| EOE-D12 | Low-stock/replenishment is deferred | Closed for R1 | No authoritative metric, threshold owner, UOM, recovery, or pending-supply policy exists in current source. Do not implement a guessed policy. |
| EOE-D13 | First notification transport is durable in-app with bounded polling | Closed for R1 | It provides reliable user value without adding unmeasured realtime/session infrastructure. Polling never renews a session. |
| EOE-D14 | No new warehouse ACL in first slice | Closed for R1 | Existing branch/legal-entity authorization remains the access boundary; responsibility is not access. |
| EOE-D15 | Approval owner for first slice | Approved | Purchasing owns requisition state and `purchasing.request.approve` eligibility; Platform Approval coordinates request/delegation. P1-01 adds explicit named or configured-pool responsibility; permission alone is not assignment. |
| EOE-D16 | Purchasing and Platform Approval decision consistency | Approved and implemented; acceptance in progress | Both modules share the caller's PostgreSQL transaction through `ITransactionalPlatformApprovalCapability`; Purchasing locks and version-checks owner state before mutation, includes Planning reservation, and records stable command outcomes. Fault, stale, replay, and approve/reject race probes passed on disposable PostgreSQL. |
| EOE-D17 | Approval pool semantics | Approved for P1-01 | Any currently eligible explicitly configured pool member may decide. No claim table is added; the owner row lock and versioned decision enforce a single winner. |
| EOE-D18 | Purchasing command replay | Approved and implemented; acceptance in progress | An append-only `purchase_requisition_command` row stores actor, command, request/result versions, and idempotency key in the owner transaction. Replays return the original result; conflicting key use fails closed. |
| EOE-D19 | An outbox route event remains actionable after source-transaction rebinding | Approved and implemented; API/Worker acceptance passed | The Worker validates current policy and resource version, then treats an already-current pending policy binding as successful idempotent delivery. It must not require its own update to have changed a row. |
| EOE-D20 | Notification visibility follows current responsibility and permission | Approved and implemented; expiration/reassignment acceptance passed; full R12 acceptance remains open | Validate recipients at occurrence creation and recheck active identity, membership, current effective policy membership, and scoped approval permission on inbox count, page, and mark-read. Real API/Worker/browser evidence proves old-recipient denial after responsibility expiry/reassignment and preserves successor notification/read history. Permission-only revocation, suspended membership, concurrency/replay, and cross-tenant/entity isolation remain unverified. |
| EOE-P3-D01 | A Purchasing receipt does not reduce a Projects open commitment; retain the open amount until invoiced, cancelled, or the PO is closed | Product Owner approved 2026-12-18; implemented and runtime-proven in EOE-P3 | `PurchaseOrderReceiptLinkedV1` contains PO/receipt identifiers but no project allocation amount. Projects must not estimate an amount from quantity or treat receipt as supplier actual. Finalized supplier invoices reduce the open commitment through the existing actual projection. Cancellation ends it as `Cancelled`; PO closure releases the remaining open amount as `Closed` while preserving recorded actuals. |

## Historical P0 prerequisites — superseded by EOE-P1-01 execution

1. The unknown-owner fallback has been replaced by a registered owner/entity permission map and focused positive/negative tests.
2. Notification retention continues to follow existing platform audit/retention policy; the migration will preserve historical rows and add only owned semantics. Legal retention periods remain outside this platform-wide slice.
3. P1-01 explicitly adopts any-eligible-member pool semantics and does not introduce generic claims.

P1-01 implementation is authorized by the current mission. Remaining gates are tracked in `ACCEPTANCE_AND_VERIFICATION_MATRIX.md` and `EXECUTION_CHECKPOINT.md`; this register does not mark the mission complete.

