# Architecture approval brief

## Recommended decisions

| Decision | Recommendation | Status |
|---|---|---|
| Product boundary | Formal `analysis` L4 business module owning analysis lifecycle and results; business pages remain in the owner module. | `ENGINEERING_RECOMMENDED` |
| Schema | One Analysis-owned schema, proposed name `business_analysis`; no application data in `public`; RLS follows existing tenant/entity/branch rules. | `ENGINEERING_RECOMMENDED` |
| Host | New minimal .NET Analysis worker process in P2, using existing PostgreSQL/RabbitMQ/observability conventions; do not add heavy work to the operational Worker. | `APPROVED` by the Product Owner task authorization on 2026-11-28 |
| Job authority | PostgreSQL durable job state is authoritative. RabbitMQ may wake or signal work but is not the source of job state. | `ENGINEERING_RECOMMENDED` |
| Pilot | Collections Hygiene over approved Subledger read capabilities. | `APPROVED` by the Product Owner task authorization on 2026-11-28 |
| Commercial packaging | Reuse existing entitlement/activation and permission projection; no new billing or quota engine in P2. | `APPROVED`; detailed commercial packaging remains outside this slice |
| Action handoff | No autonomous command. A separately authorized, revalidated handoff may be added only after the owning workflow contract exists. | `USER_LOCKED`; handoff deferred |

## Decisions now closed by Product Owner authorization

1. Collections Hygiene is the first pilot.
2. Analysis reuses existing entitlement, activation and lifecycle controls; no parallel commercial engine is added.
3. A separate Analysis worker deployment unit is accepted.
4. Review is available to the effectively authorized finance/receivables-manager projection; no hardcoded job title or SLA is invented.

## Rejected alternatives

- A global AI/Intelligence navigation area: violates the user-locked business-context rule.
- A second truth in Planning, Banking, CRM, Ledger, Inventory or Payments: violates module ownership.
- Heavy jobs inside the existing operational Worker: no independent pool, failure or deployment isolation.
- Direct cross-module SQL, arbitrary exports or unrestricted table scans: violates ownership, security and performance boundaries.
- Python/vector/DWH/Kafka/new gateway in P1: no proven need or approved ADR.
- Automatic runs on read, refresh, event or schedule: explicitly rejected by product requirements.
