# Module 29 Backend Execution Checkpoint

Authorized scope: Module 29 backend/database implementation plus the approved shared Communication Integration Foundation. Frontend is outside this mission.

## Completed and verified

- Repository governance and Module 29 canonical pack were reconciled against the existing modular-monolith structure.
- Added the provider-neutral Communication contract and platform-owned account/outbound/inbound persistence baseline.
- Added Meta WhatsApp, Twilio WhatsApp, and Email adapter seams; provider credentials are represented only by references.
- Added Support module registration, manifest, tenant-scoped case/conversation/message schema with forced RLS, core authenticated endpoints, seed data, and lifecycle unit tests.
- Added versioned Support SLA/calendar/pause foundations, deterministic business-calendar clock rules, Support team/queue/capacity/presence/routing persistence, and seeded Customer Care/New queue scenarios.
- Added Support operational foundations for unknown external identities, categories, typed source references, phone interaction logs, idempotent owner handoffs, Knowledge search/articles/templates, known issues, CSAT, and merge/split case relations.
- Added authenticated API acceptance for external identity resolution, typed references, phone log, quality handoff, CSAT, Knowledge search, split→merge relation lifecycle, waiting-on and structured resolution fields.
- Added Directory-confirmed external identity linking with immutable reassignment history, atomic agent claim with conflict protection, and structured case triage with category label snapshots.
- Added deterministic SLA policy resolution with a fallback policy, business-calendar deadline calculation, idempotent `support_case_sla` allocation, and authenticated acceptance of persisted resolution deadlines.
- Added SLA pause/resume persistence on supported Waiting transitions, case SLA reads, and an authenticated at-risk worklist endpoint.
- Added deduplicated Support escalation creation and lifecycle status updates.
- Added seeded default queue routing, non-mutating routing preview, committed routing decisions, and case queue ownership persistence.
- Added queue worklist, atomic `assign-next` selection with row locking, and agent presence/capacity updates.
- Added Knowledge article version persistence with Draft → InReview → Published → Retired lifecycle endpoints, article publication synchronization, and authenticated acceptance of version review/publication.
- Added explicit handoff state transitions with lifecycle validation after idempotent handoff creation.
- Added signed Meta/Twilio inbound webhook endpoints, durable communication inbound/delivery event handling, monotonic delivery state application, Communication outbox publication, and a RabbitMQ/Inbox Support inbound projection consumer.
- Added seeded Support permissions to the canonical administrator role and durable state-history entries for assignment-driven `Open → InProgress` and customer follow-up reopen transitions.
- Recovered the local Docker stack from `backend/appsettings.Development.json`; PostgreSQL, RabbitMQ, Redis, MinIO, and ClamAV were healthy/running for local verification.
- Fresh disposable PostgreSQL acceptance database applied all 298 ordered scripts from 29 manifests and produced the canonical two-tenant development seed, including five Support cases and the no-provider scenario.
- Real authenticated HTTP acceptance passed: 1 Support API test covering tenant authorization, idempotent creation, triage, identity linking, SLA allocation/read, escalation, routing preview/commit, Knowledge article version review/publication, handoff acceptance, assignment, claim, customer reply, internal note, waiting/resolved/closed lifecycle, close-to-follow-up reopen, persisted messages, SLA pause closure, state history, and split→merge relation lifecycle.
- Real PostgreSQL Communication acceptance passed 1/1: inbound event and outbox are deduplicated; provider delivery callbacks are durable, idempotent, and monotonic; normalized inbound messages create one Support thread/message projection.
- Support domain tests now pass 8/8, including pause policy, business-calendar weekend skipping, and historical breach/completion evaluation.
- API, Support, and DbMigrator projects compile successfully.

## Unfinished

HD03–HD46 remain unimplemented or unverified beyond the implemented communication, operational, classification, escalation, and SLA foundations. In particular, full routing decisions, authenticated external portal, Knowledge author/review/publish lifecycle, AI Tool Layer, owner handoff execution/retry, migration/import, privacy/retention workflows, and full live RabbitMQ/provider acceptance remain open.

## Next executable action

Expand Support persistence/API slices in dependency order: queue work/capacity and portal authorization, handoff execution/retry, privacy/retention, AI contracts, and final release gates. Preserve the continuation database for this run.

Evidence valid after the last verified milestone: continuation migration+seed applied 298 ordered scripts and produced both tenant Support scenarios; `dotnet build backend/Backend.sln --no-restore` and the IntegrationTests build passed with 0 warnings/0 errors; Support domain tests passed 8/8; authenticated Support API acceptance passed 1/1 after the queue-work/presence changes; earlier combined Communication webhook and Support API acceptance passed 2/2 after the preceding SLA change. The architecture suite remains 22/23 with the same pre-existing repository-structure failure in `Modules.Analysis` (`AnalysisBackgroundWorker.cs` and `AnalysisRepository.cs`). The persistent `todir` database retains the pre-existing checksum mismatch for `expenses-forward-fix-runtime-audit-privileges.sql`; it was not modified. Live provider delivery remains intentionally unconfigured.
