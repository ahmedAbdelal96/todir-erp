# Decision register

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| EA-001 | Manual explicit run only; no implicit Analysis runs. | Product Owner | `USER_LOCKED` | Product requirements and README contract. |
| EA-002 | Immutable historical result with provenance and filter snapshot. | Product Owner | `USER_LOCKED` | Persistence and UX contracts in this package. |
| EA-003 | Analysis is an L4 business capability, not an assumed L6 layer. | Engineering | `ENGINEERING_RECOMMENDED` | Current manifest layers and explicit host registration. |
| EA-004 | Analysis durable jobs use PostgreSQL; no new broker. | Engineering | `ENGINEERING_RECOMMENDED` | Existing PostgreSQL/RabbitMQ/Worker evidence. |
| EA-005 | Heavy computation runs in a separate minimal .NET process role. | Engineering / Operations | `APPROVED` | Product Owner authorization in the attached task on 2026-11-28; the existing operational Worker remains unchanged. |
| EA-006 | Collections Hygiene is first pilot. | Product Owner | `APPROVED` | Product Owner authorization in the attached task on 2026-11-28. |
| EA-007 | Subledger/owner capabilities are the only source path; no direct Analysis table reads. | Engineering | `USER_LOCKED` + `ENGINEERING_RECOMMENDED` | Module manifests and provider pattern. |
| EA-008 | Current-balance pilot does not promise historical knowledge-time reconstruction. | Engineering / Product | `ENGINEERING_RECOMMENDED` | Subledger pack requires immutable application history for historical aging. |
| EA-009 | No autonomous business command or “AI approval”. | Product Owner | `USER_LOCKED` | Recommendation lifecycle contract. |
| EA-010 | Commercial entitlement and quota policy. | Product Owner | `DEFERRED` | Reuse existing entitlement, activation and lifecycle projection; no parallel billing or quota engine is introduced in P2. |

### Approval closure

The Product Owner task authorization on 2026-11-28 approves PO-01 Collections Hygiene, PO-02 formal L4 Analysis, PO-03 the separate minimal worker, PO-04 reuse of existing commercial controls, PO-05 effective finance/receivables-manager authorization, and PO-06 advisory recommendations only. The implementation remains limited to the approved first vertical slice.

### Superseded statements

Any earlier statement that Planning lacks a runtime owner is `SUPERSEDED` by the current Planning closure register and repository state. The old P0 evidence is not rewritten; it remains an as-of record.

### P3 verification decisions

| ID | Decision | Owner | Status | Evidence / next action |
|---|---|---|---|---|
| P3-001 | Receivable balances use Subledger polarity; debit is positive, credit reduces net receivables, and available credit is a separate positive metric. | Finance/domain owner | `NEEDS_OWNER_APPROVAL` | Deterministic fixture and `collections-business-acceptance.md`; approve wording and sign presentation. |
| P3-002 | Collections analysis does not claim cash collection or bank-reconciled balance without an approved Payments/Banking read capability. | Finance/domain + module owners | `ENGINEERING_RECOMMENDED` | Explicit runtime warning and definition v2; add only in a future authorized scope. |
| P3-003 | Current-source limitation remains explicit; historical knowledge-time and branch extraction are not inferred from request fields. | Product/Engineering | `APPROVED_FOR_PILOT_WITH_LIMITS` | Source contract and acceptance evidence; future scope requires owner capability. |
