# Module 29 Backend Execution Checkpoint

Authorized scope: Module 29 backend/database implementation plus the approved shared Communication Integration Foundation. Frontend is outside this mission.

## Completed and verified

- Repository governance and Module 29 canonical pack were reconciled against the existing modular-monolith structure.
- Added the provider-neutral Communication contract and platform-owned account/outbound/inbound persistence baseline.
- Added Meta WhatsApp, Twilio WhatsApp, and Email adapter seams; provider credentials are represented only by references.
- Added Support module registration, manifest, tenant-scoped case/conversation/message schema with forced RLS, core authenticated endpoints, seed data, and lifecycle unit tests.
- Added versioned Support SLA/calendar/pause foundations, deterministic business-calendar clock rules, Support team/queue/capacity/presence/routing persistence, and seeded Customer Care/New queue scenarios.
- Added signed Meta/Twilio inbound webhook endpoints, durable communication inbound/delivery event handling, monotonic delivery state application, Communication outbox publication, and a RabbitMQ/Inbox Support inbound projection consumer.
- Added seeded Support permissions to the canonical administrator role and durable state-history entries for assignment-driven `Open → InProgress` and customer follow-up reopen transitions.
- Recovered the local Docker stack from `backend/appsettings.Development.json`; PostgreSQL, RabbitMQ, Redis, MinIO, and ClamAV were healthy/running for local verification.
- Fresh disposable PostgreSQL acceptance database applied all 291 ordered scripts from 29 manifests and produced the canonical two-tenant development seed, including five Support cases and the no-provider scenario.
- Real authenticated HTTP acceptance passed: 1 Support API test covering tenant authorization, idempotent creation, assignment, customer reply, internal note, waiting/resolved/closed lifecycle, close-to-follow-up reopen, persisted messages, and state history.
- Real PostgreSQL Communication acceptance passed 1/1: inbound event and outbox are deduplicated; provider delivery callbacks are durable, idempotent, and monotonic; normalized inbound messages create one Support thread/message projection.
- Support domain tests now pass 8/8, including pause policy, business-calendar weekend skipping, and historical breach/completion evaluation.
- API, Support, and DbMigrator projects compile successfully.

## Unfinished

HD03–HD46 remain unimplemented or unverified beyond the implemented communication and SLA/routing foundations. In particular, requester identity resolution, SLA case allocation/monitoring, full routing decisions, portal, Knowledge, CSAT, AI Tool Layer, owner handoffs, migration/import, and full live RabbitMQ/provider acceptance remain open.

## Next executable action

Expand Support persistence/API slices in dependency order: identity/category/typed references, SLA allocation and routing decisions, portal/knowledge/CSAT, handoffs, privacy/retention, and final release gates. Preserve the continuation database for this run.

Evidence valid after the last verified milestone: fresh continuation migration+seed applied 292 ordered scripts and produced both tenant Support scenarios; `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --filter FullyQualifiedName~SupportApiAcceptanceTests` passed 1/1; Communication PostgreSQL acceptance passed 1/1; `dotnet test backend/Tests/Modules/Support/SupportTests.csproj --no-restore` passed 8/8; `dotnet build backend/Backend.sln --no-restore` passed with 0 warnings/0 errors. The architecture suite remains 22/23 with the same pre-existing repository-structure failure in `Modules.Analysis` (`AnalysisBackgroundWorker.cs` and `AnalysisRepository.cs`). The persistent `todir` database retains the pre-existing checksum mismatch for `expenses-forward-fix-runtime-audit-privileges.sql`; it was not modified. Live provider delivery remains intentionally unconfigured.
