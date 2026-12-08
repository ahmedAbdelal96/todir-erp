# EOE-P0 Decision Register

| ID | Decision | Status | Rationale / consequence |
|---|---|---|---|
| EOE-D01 | Responsibility is separate from permission | Approved governing principle | Prevents assignment UI from becoming an ACL and preserves backend authorization authority |
| EOE-D02 | Owner modules remain source of truth | Approved governing principle | Platform coordinates contracts and projections; it does not query or write module tables |
| EOE-D03 | Use one platform coordination path, not a second workflow engine | Recommended | Existing approvals, outbox/inbox, and owner policies are reused; only missing coordination semantics are added |
| EOE-D04 | Notifications and actionable work are separate concepts | Approved design direction | Reading an alert must not authorize a decision; work requires owner action validation |
| EOE-D05 | Existing notification tables are extended additively | Recommended | Preserves current producers and delivery evidence while enabling dedupe/read/Unknown/lease semantics |
| EOE-D06 | External channels stay behind Communication | Approved architecture boundary | Avoids duplicated provider credentials, sender logic, and delivery ownership |
| EOE-D07 | Inventory/Purchasing is the first vertical proof | Recommended, pending P0 closure | It exercises resource ownership, approval, routing, inventory truth, and realistic Arabic workflows |
| EOE-D08 | HR is optional for operational routing | Approved design direction | Small companies need explicit setup without fabricated employee-manager data |
| EOE-D09 | Unknown/ambiguous routing is an exception, not broadcast | Approved safety rule | Missing configuration must be visible and recoverable without data leakage |
| EOE-D10 | Analysis is current but its P0 evidence must be reconciled | Required correction | Current worker/source/UI contradict stale evidence; no maturity claim should rely on stale documents |
| EOE-D11 | Packs 30–32 remain deferred | Approved scope boundary | No subscription, marketplace, or shipping implementation is authorized by this mission |

## Unresolved decisions before P1

1. Exact Inventory replenishment metric and threshold owner (warehouse, product policy, or planning policy).
2. Canonical storage owner for generic responsibility assignments versus owner-defined assignments.
3. Notification retention, user preference, and privacy policy for historical deliveries.
4. Whether the first slice should include only in-app notifications or a Communication-backed email proof after in-app semantics pass.
5. Exact approval pool/delegation semantics for Purchasing requisitions where no individual buyer is configured.

These are genuine product or architecture decisions. Ordinary implementation choices remain with the senior implementation owner.

