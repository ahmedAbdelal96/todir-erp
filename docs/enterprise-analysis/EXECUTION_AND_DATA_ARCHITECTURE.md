# Execution, persistence, recommendations and security architecture

## Proposed Analysis-owned records

P2 may add these records under `business_analysis`: `analysis_definition`, `analysis_definition_version`, `analysis_run`, `analysis_run_filter`, `analysis_job`, `analysis_job_attempt`, `analysis_result`, `analysis_result_section`, `analysis_evidence_reference`, `analysis_recommendation`, `analysis_recommendation_review`, `analysis_recommendation_outcome`, and append-only audit/provenance records. Names are design identifiers, not current tables.

Every tenant-scoped record carries tenant and legal-entity scope where applicable; branch scope is explicit where the owner contract supports it. RLS is enabled and forced using current platform patterns. Unique constraints include definition/version/scope/filter fingerprint and source/result identity as needed for idempotency. Results are immutable after publication; operational run/job status, freshness, lease and retry counters are mutable records kept separate from result content.

## Job lifecycle

`requested → queued → running → publishing → published` and terminal `cancelled`, `failed`, `expired`. Attempts carry lease id, worker id, started/heartbeat/completed timestamps, retry number, error code and source watermark. Claim uses a transaction with bounded lease and fencing token; stale claims are recoverable. Retry policy distinguishes transient source/transport errors from deterministic validation/authorization/data errors. Cancellation is cooperative, persisted and checked between bounded source pages and algorithm stages.

Processing is at-least-once. Publication is effectively-once through an immutable result key, idempotent publication transaction and fencing; the design does not claim exactly-once computation. Per-tenant concurrency, global concurrency, source page size, job timeout and memory limits are explicit configuration with kill switch and backpressure. One bad tenant/run cannot starve others.

## Recommendation lifecycle

`source fact → metric → signal → recommendation → human review → owner action (optional) → outcome`. Deterministic rules are the P2 baseline. A recommendation contains the triggering facts/evidence references, explanation, options, supportable impact, risks, limits, freshness and rule/definition version. Human review is not accounting approval and does not mutate the owner record. Any future action handoff revalidates current permissions, scope, record version and business invariants through the owner workflow.

## Security and entitlement contract

Proposed permission vocabulary: `analysis.catalog.read`, `analysis.run.create`, `analysis.run.read_own`, `analysis.history.read`, `analysis.result.read`, `analysis.evidence.read`, `analysis.recommendation.read`, `analysis.recommendation.review`, `analysis.run.cancel`, and `analysis.action.request`. These are permission descriptors for P2 review, not registered permissions today. A user who can create a run must receive an explicit own-run/result policy; create must not imply unrestricted tenant history.

Effective access is evaluated with the selected tenant/legal entity/branch, role membership, record policies, module lifecycle and entitlement. Tenant switch, scope change, revocation or activation change invalidates cached access and stale result views. Worker access is a service identity constrained to the run’s stored scope and source capability; it never bypasses RLS or impersonates a broader tenant. Evidence endpoints authorize the referenced source scope again.

No separate AI ACL, customer database, quota engine or subscription system is permitted. Commercial treatment and customer-visible quota remain `NEEDS_OWNER_APPROVAL`.

## P4-A execution protection

The durable PostgreSQL job queue remains authoritative. `claim_next_job` now orders runnable work by the number of active, unexpired leases for the tenant, then by the existing retry/creation/identity order. A transaction-scoped advisory lock covers only claim admission so concurrent worker replicas cannot both observe the same tenant as idle; it does not serialize analysis execution or publication. Expired leases remain reclaimable. A partial `(tenant_id, legal_entity_id, due_date, id)` index supports the Subledger-owned current open Receivable cursor. The source RepeatableRead boundary, exact decimal arithmetic, evidence bound, fail-closed completeness and atomic publication are unchanged.

## P4-B execution and security closure

Admission is tenant-scoped and serialized only for the short decision transaction. A configured pending-run ceiling rejects new non-idempotent submissions with `analysis.admission_capacity`; a retry with the same request identity returns the stored run and its current status, including terminal status. This is an operational fairness guardrail, not a billing or commercial quota.

The API and worker have explicit processing kill switches. Readiness reports unavailable while the worker is disabled. Cancellation, review, and publication revalidate the stored legal entity's Analysis lifecycle and entitlement. Publication fails closed when that capability is unavailable, and the persisted failure surface is a safe code rather than failure detail. Analysis job claim/lease functions are explicitly executable by `erp_app` only; PUBLIC execution is revoked by a forward-only migration.

Both template0 creation and existing-schema upgrade are required migration checks. Applied baseline checksums are immutable; planning idempotency columns belong to the existing planning forward-fix. See the P4-B evidence for command-level results and local RabbitMQ limitation.

## P4-B-F final backend reliability contract

An idempotent submission is resolved inside the tenant/legal-entity transaction before pause or capacity admission. The recovery identity includes tenant, legal entity, actor, active membership and request hash; an exact authorized retry returns the persisted run, while a changed request receives a generic conflict without disclosing another request. New work remains subject to the submission kill switch and bounded pending-run ceiling.

Authorization re-reads active identity and membership state, and each run, result, evidence and recommendation read is scoped to the stored tenant/legal entity and actor policy. Cursor tokens are bound to the endpoint, run, tenant, legal entity, row identity and timestamp. Evidence publication remains fail-closed, reserves mandatory evidence for each selected recommendation before sampling, deduplicates by canonical stable identity, and never exceeds 500 rows.

The API process-local submission switch is intentionally separate from the worker process-local enablement switch. Worker readiness requires the worker loop to be enabled and to have emitted a recent heartbeat, in addition to database schema readiness. This is an operational restart contract, not a dynamic cluster-wide configuration claim. The forward-only Redis scope-security migration restores strict tenant/dependency/entity/branch validation after the historical HR script ordering overwrite without rewriting applied journals.
