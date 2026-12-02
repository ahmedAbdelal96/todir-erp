# Module 29 Backend Execution Checkpoint

Authorized scope: Module 29 backend/database implementation, approved shared Communication Integration Foundation, Core AI Tool Layer, Development Seed, and local runtime verification. Frontend and Product/UX acceptance remain outside this mission.

## Completed and verified in this continuation

- Reconciled Support case lifecycle to `New`, `Open`, `Resolved`, `Closed`, `Cancelled`, and `Merged`; `WaitingOn` is a separate pause field, not a lifecycle state. Legacy states are normalized by forward migrations and the canonical database constraint is enforced.
- Completed official HTTP adapter paths for Meta WhatsApp Cloud API and Twilio WhatsApp: credential resolution, authentication, text/template/media payloads, provider references, webhook media normalization, delivery/error classification, capability checks, and retry-uncertain handling.
- Added persisted inbound media references and template-language migration coverage.
- Preserved tenant-scoped Communication persistence independently of Support; controlled-provider PostgreSQL acceptance covers Meta text, Twilio template, and Twilio media.

## Remaining evidence and boundaries

- Real cross-owner acceptance is now captured by `CrossOwnerAcceptanceTests`: authenticated concurrent Sales/Payments/CRM creation, duplicate handoff behavior, and deterministic owner-commit recovery pass. Sales and Payments each persist the real owner object before an injected completion interruption; retry recovers the same object without duplication, Sales consumes the full remaining returnable quantity, Payments produces no refund effect, and CRM retains advisory-lock convergence.
- Sales authorization recovery is implemented and verified on the disposable stack: the `sales` seed role now receives the manifest's order/return/history permissions, while administrator receives the full Sales fixture permissions. A durable isolated Sales order was created through the API and read/confirmed/fulfilled as the seeded Delta sales identity; the under-scoped office boundary remains covered by the existing Support/API authorization acceptance.
- Support owner context scope enforcement now rejects mismatched or missing `legalEntityId`/`customerPartyId` values for `returns`, `refunds`, and `crm` handoffs before invoking an owner capability. The existing quality/service handoff acceptance and the isolated Sales authorization acceptance pass after this correction; the dedicated Sales Return/Payments/CRM owner acceptance also passes on the disposable seeded stack.
- Support handoff references are now owner-write-only: the generic status endpoint rejects linked-object input, completion writes the verified owner result directly, conflicting completed references fail explicitly, and rejected/cancelled states cannot be completed or reopened by a late owner failure. Frontend/Product acceptance and HD39–HD46 UX gates remain outside this backend mission; backend HD23/HD45 evidence is complete.
- Architecture remains expected at 22/23 because of the pre-existing repository-structure violation in `backend/Modules/Analysis/AnalysisBackgroundWorker.cs` and `AnalysisRepository.cs`; those unrelated files remain untouched.
- Persistent `todir` is untouched. Its pre-existing checksum mismatch for `expenses-forward-fix-runtime-audit-privileges.sql` remains outside this mission.
- Fresh empty PostgreSQL initialization (`DbMigrator -- --seed development`) is now verified end-to-end with zero manual SQL intervention after adding deterministic `MigrationPriority` entries in `backend/DbMigrator/Program.cs` for `platform-kernel-forward-fix-communication-*.sql`, `support-forward-fix-operational-foundations.sql`, `support-forward-fix-sla-routing.sql`, `support-forward-fix-handoff-execution.sql`, and `support-forward-fix-sla-monitor.sql`.
- Added `/api/v1/support/portal/context`, authenticated portal principal resolution (`PortalIdentityAsync`), `GET /cases` `customerPartyId`/`search` filters, `caseNumber`/`subject` on `SupportSlaRiskView`, and canonical Support & Portal seed roles/users in `IdentitySeed.cs` / `SupportSeed.cs`.

## Next executable action

Latest Product Owner correction pass: Support inbox search now uses the authoritative API search and total count; reports localize metric names/units and distinguish unavailable observations; Knowledge/admin/portal wording and import/privacy flows were corrected; portal messages expose author type; the case-list contract is `{ items, total }`. Support slice, localization, frontend architecture, API drift, frontend build, and backend API build pass. Full TypeScript remains blocked by unrelated pre-existing Subledger errors, and real-stack rerun is blocked by the local Docker PostgreSQL guard timing out; no Product Owner approval is claimed until those gates are rerun and fresh screenshots are inspected.

The independent CrossOwner fixture now accepts a canonical seeded returnable Sales order as a valid source when available stock has already been consumed, rather than depending on a leftover stock-balance row. Rerun it against the canonical disposable database with the repository's PostgreSQL admin connection, then commit/push. Keep frontend/Product acceptance and the unrelated Analysis architecture baseline explicitly separate.
