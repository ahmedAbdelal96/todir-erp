# EOE-P0 Acceptance and Verification Matrix

Statuses in this P0 document are evidence statuses, not implementation claims: `SOURCE DESIGN`, `PARTIAL`, `UNVERIFIED`, `BLOCKED`, or `DEFERRED`.

| ID | Required scenario | Oracle / proof | Current status |
|---|---|---|---|
| R01 | Tenant isolation | Two tenants; query, deep-link, notification, and work item cannot cross | UNVERIFIED — runtime unavailable |
| R02 | Legal-entity and branch isolation | Same user across entities/branches sees only trusted scope | UNVERIFIED — runtime unavailable |
| R03 | Responsibility resolution | Explicit owner, pool, backup, ambiguity, no-owner exception | SOURCE DESIGN |
| R04 | Notification dedupe | Redelivered event creates one semantic notification | SOURCE DESIGN |
| R05 | Notification failure recovery | Crash after claim, retryable failure, Unknown provider result, operator visibility | SOURCE DESIGN |
| R06 | My Work filtering | Only current authorized work appears; stale/revoked item is non-actionable | SOURCE DESIGN |
| R07 | Approval decision integrity | Requester cannot decide own request; resource/policy version is revalidated | PARTIAL — current platform capability exists; unified work proof absent |
| R08 | Delegation/substitution | Effective dates, scope, and audit are enforced | PARTIAL — capability exists; runtime proof absent |
| R09 | Inventory receipt | Stock, batch/lot, cost, branch/entity, and audit invariants remain true | PARTIAL — Purchasing receipt vertical proof is current; full owner-module financial and authorization matrix remains open |
| R10 | Low-stock routing | Trusted metric/threshold routes to configured replenishment owner | SOURCE DESIGN — threshold decision unresolved |
| R11 | Purchasing requisition | Approval policy and responsibility route to eligible buyer/approver | PARTIAL — module workflow exists; unified work absent |
| R12 | Routing change safety | Transfer/revocation suppresses unauthorized pending actions | SOURCE DESIGN |
| R13 | Arabic RTL UX | Glossary, RTL, readable status/action, no technical leakage | UNVERIFIED — real browser unavailable |
| R14 | Responsive work queue | Mobile and desktop preserve action clarity and no overflow | UNVERIFIED — real browser unavailable |
| R15 | Search permission boundary | Global search is bounded, tenant-scoped, and authorization-filtered | DEFERRED to P4 |
| R16 | Traceability | Resource, work, notification, decision, and delivery timeline is append-only and explainable | SOURCE DESIGN |
| R17 | Go-live readiness | Missing assignments/policies/integrations are explicit blockers | DEFERRED to P5 |
| R18 | Reliability/performance | Retry, bounded query, indexes, concurrency, and operational budgets pass on real stack | BLOCKED — services/test hosts unavailable |

## Gate mapping

| Capability gate | Required scenarios |
|---|---|
| C01 routing | R03, R10, R12 |
| C02 notifications | R04, R05, R13 |
| C03 My Work/approvals | R06, R07, R08, R11 |
| C04 policies | R07, R10, R11, R17 |
| C05 search | R15 |
| C06 documents/sharing | R16 plus module-specific document proofs |
| C07 traceability | R12, R16 |
| C08 workspaces | R06, R13, R14 |
| C09 intelligence | R16, R17, Analysis evidence reconciliation |
| C10 productivity | R13, R14, module task timing |
| C11 go-live | R03, R08, R10, R17 |
| C12 reliability/security/performance | R01, R02, R04, R05, R07, R18 |

No scenario is marked PASS in P0. Passing static checks are recorded in the repository reconciliation document but do not replace these acceptance journeys.

## Current local reconciliation — 2026-12-08

The current bounded Inventory delivery has executable local evidence for Purchasing and Sales/POS vertical slices at source `cbf45bf2226f635ace81ba21a53e54bd7ddb8d10`: QA-11/QA-11b 2/2, Purchasing 10/10, real API receipt 1/1, procure-to-receipt 1/1, Sales identity/fulfillment 1/1, CrossOwner recovery 5/5, POS 16/16, Inventory 16/16, Quality 28/28, Architecture 23/23, frontend unit 321/321, frontend architecture/localization/API drift, and real browser 2/2 on isolated PostgreSQL runtimes. Transfer receipt replay hashing, exact replay, changed-date rejection, and visible posting-date validation are now covered in source. This evidence does not promote the P0 scenarios to PASS and does not close the remaining Inventory Operational Excellence mission.

