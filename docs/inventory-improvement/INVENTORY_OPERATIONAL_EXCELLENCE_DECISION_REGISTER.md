# Inventory Operational Excellence — Decision Register

| ID | Decision | State | Boundary |
|---|---|---|---|
| D01 | Preserve the existing modular-monolith ownership and source-of-truth contracts. | Frozen | Inventory owns stock truth; owner modules provide source identity and financial facts through capabilities/events. |
| D02 | Use real server-owned bounded lists and a separate complete aggregate for overview counters. | Implemented | Detail pages are bounded; counters do not imply that the loaded page is the full population. |
| D03 | Reservation expiry is not performed by read queries. | Implemented | Worker/explicit mutation transitions expiry; read paths remain read-only. |
| D04 | Product identity is resolved through Catalog. | Implemented | No UI fallback product identity or hardcoded sample item is accepted. |
| D05 | Physical-count line identity is unique per position. | Implemented | Snapshot creation uses a distinct database identity for each line in one transaction. |
| D06 | Missing source lineage is displayed as unavailable. | Implemented | No fabricated purchase number, warehouse distribution, date, or source document. |
| D07 | Historical FX, unknown historical origin, durable source tracking, and Service multi-charge identity remain governed deferrals/dependencies from the supplied specification. | Deferred/dependency | These are not silently implemented or used to waive mandatory Inventory correctness. |
| D08 | The current delivery is a bounded implementation evidence package, not module completion or production certification. | Active | Explicit operational acceptance remains outstanding while mandatory oracle coverage is incomplete. |
| D09 | Close the first Purchasing receipt vertical slice only within its proven boundary. | Active | Payload-hash replay, changed-payload rejection, source identity, Inventory receipt permission revalidation, non-valuated cost normalization, and the real QA/API proofs are current; the full Purchasing → Quality → Inventory → Ledger oracle and remaining vertical workflows remain open. |
| D10 | Close the Sales/POS fulfillment slice only within its current executable evidence. | Active | Sales fulfillment/recovery and POS 16/16 are current on isolated local databases; full remaining Inventory owner-module matrix, performance envelope, and final operational acceptance remain open. |
| D11 | Serialize Purchasing receipt admission per tenant, legal entity, and purchase order until the cross-owner receipt attempt completes. | Implemented | A PostgreSQL advisory session lock and replay recheck protect the covered policy/Quality/Inventory/Purchasing path; QA-11e proves no duplicate stock or orphan effects for concurrent commands. |
| D12 | Treat Instant transfer as one user confirmation over the existing draft-plus-ship backend contract, while preserving stable retry identity. | Implemented within bounded scope | Backend PostgreSQL proof covers Instant and InTransit conservation/replay. Browser mutation, multi-line custody, branch authorization, and revocation remain mandatory open acceptance work. |

