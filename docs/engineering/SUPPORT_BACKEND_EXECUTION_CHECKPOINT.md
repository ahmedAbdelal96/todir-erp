# Module 29 Backend Execution Checkpoint

Authorized scope: Module 29 backend/database implementation, approved shared Communication Integration Foundation, Core AI Tool Layer, Development Seed, and local runtime verification. Frontend and Product/UX acceptance remain outside this mission.

## Completed and verified in this continuation

- Reconciled Support case lifecycle to `New`, `Open`, `Resolved`, `Closed`, `Cancelled`, and `Merged`; `WaitingOn` is a separate pause field, not a lifecycle state. Legacy states are normalized by forward migrations and the canonical database constraint is enforced.
- Completed official HTTP adapter paths for Meta WhatsApp Cloud API and Twilio WhatsApp: credential resolution, authentication, text/template/media payloads, provider references, webhook media normalization, delivery/error classification, capability checks, and retry-uncertain handling.
- Added persisted inbound media references and template-language migration coverage.
- Preserved tenant-scoped Communication persistence independently of Support; controlled-provider PostgreSQL acceptance covers Meta text, Twilio template, and Twilio media.

## Remaining evidence and boundaries

- Independent `CrossOwnerAcceptanceTests` now pass `5/5` on a fresh seeded disposable database after constraining the Sales source lookup to the exact customer; the five checks include owner-commit recovery, duplicate prevention, full-quantity consumption, review-only Payments behavior, and terminal cancellation/rejection protection.
- Sales authorization recovery is implemented and verified on the disposable stack: the `sales` seed role now receives the manifest's order/return/history permissions, while administrator receives the full Sales fixture permissions. A durable isolated Sales order was created through the API and read/confirmed/fulfilled as the seeded Delta sales identity; the under-scoped office boundary remains covered by the existing Support/API authorization acceptance.
- Support owner context scope enforcement now rejects mismatched or missing `legalEntityId`/`customerPartyId` values for `returns`, `refunds`, and `crm` handoffs before invoking an owner capability. The existing quality/service handoff acceptance and the isolated Sales authorization acceptance pass after this correction; the dedicated Sales Return/Payments/CRM owner acceptance also passes on the disposable seeded stack.
- Support handoff references are now owner-write-only: the generic status endpoint rejects linked-object input, completion writes the verified owner result directly, conflicting completed references fail explicitly, and rejected/cancelled states cannot be completed or reopened by a late owner failure. Frontend/Product acceptance and HD39–HD46 UX gates remain outside this backend mission; backend HD23/HD45 evidence is complete.
- Architecture verification is `23/23 PASS` in independent GitHub Actions run #23. The later Analysis commits on `origin/dev` remain outside the Support implementation scope and were preserved.
- Persistent `todir` is untouched. Its pre-existing checksum mismatch for `expenses-forward-fix-runtime-audit-privileges.sql` remains outside this mission.
- Fresh empty PostgreSQL initialization (`DbMigrator -- --seed development`) is now verified end-to-end with zero manual SQL intervention after adding deterministic `MigrationPriority` entries in `backend/DbMigrator/Program.cs` for `platform-kernel-forward-fix-communication-*.sql`, `support-forward-fix-operational-foundations.sql`, `support-forward-fix-sla-routing.sql`, `support-forward-fix-handoff-execution.sql`, and `support-forward-fix-sla-monitor.sql`.
- Added `/api/v1/support/portal/context`, authenticated portal principal resolution (`PortalIdentityAsync`), `GET /cases` `customerPartyId`/`search` filters, `caseNumber`/`subject` on `SupportSlaRiskView`, and canonical Support & Portal seed roles/users in `IdentitySeed.cs` / `SupportSeed.cs`.

## Official closure checkpoint (2026-12-03)

- Accepted Support candidate: `7de544630d4d910569ad165827d1fba6458682c2`.
- Independent Linux run [#23](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47081534782) passed the complete Support real-stack suite `8/8`, including `HD-ROLE-03A`, `HD-ROLE-03B`, `HD-ROLE-03C`, and `HD-RESOURCE-01`, with the canonical Development Seed and PostgreSQL, RabbitMQ, MinIO, and ClamAV services. Frontend tests were `311/311`; Architecture was `23/23`; Release build, TypeScript, localization, API drift, and dotnet format verification passed.
- The authoritative Support cross-owner, recovery, refund-concurrency, attachment-security, authorization, and controlled-provider evidence remains recorded in the focused backend tests and the accepted candidate's run package. The default production rate-limit regression remains independently enforced; the acceptance workflow's elevated API permit is isolated to the disposable runner.
- Current `origin/dev` is `3a1b3d09ca20f1bc0001a6f7574bacdecbacaf49`, containing the import implementation fix and immutable workflow pin while preserving unrelated Analysis changes. Run #26 tested the corrected candidate; infrastructure and mandatory quality gates completed, but Support acceptance exited `1` after 52 seconds. The published artifact requires detailed Playwright inspection before closure.
- A historical JSON parsing HTTP 500 is not classifiable from the available run artifact without its response body/trace. Current source behavior treats malformed browser JSON as a client-side parse rejection and backend business validation as HTTP 400; no release-blocking regression was reproduced.
- Remaining boundary: inspect the run #26 Playwright artifact/logs to identify the remaining Support assertion, apply only the confirmed import correction, then rerun the complete Linux acceptance. Explicit Product Owner approval is pending; live commercial provider activation remains deferred. Do not declare `MODULE COMPLETE`.

The independent CrossOwner fixture now accepts a canonical seeded returnable Sales order as a valid source when available stock has already been consumed and requires the exact Support customer, rather than depending on a mismatched or leftover record.
