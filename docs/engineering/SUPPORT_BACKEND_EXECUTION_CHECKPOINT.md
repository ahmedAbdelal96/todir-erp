# Module 29 Backend Execution Checkpoint

Authorized scope: Module 29 backend/database implementation, approved shared Communication Integration Foundation, Core AI Tool Layer, Development Seed, and local runtime verification. Frontend and Product/UX acceptance remain outside this mission.

## Completed and verified in this continuation

- Reconciled Support case lifecycle to `New`, `Open`, `Resolved`, `Closed`, `Cancelled`, and `Merged`; `WaitingOn` is a separate pause field, not a lifecycle state. Legacy states are normalized by forward migrations and the canonical database constraint is enforced.
- Completed official HTTP adapter paths for Meta WhatsApp Cloud API and Twilio WhatsApp: credential resolution, authentication, text/template/media payloads, provider references, webhook media normalization, delivery/error classification, capability checks, and retry-uncertain handling.
- Added persisted inbound media references and template-language migration coverage.
- Preserved tenant-scoped Communication persistence independently of Support; controlled-provider PostgreSQL acceptance covers Meta text, Twilio template, and Twilio media.

## Remaining evidence and boundaries

- Real cross-owner acceptance is now captured by `CrossOwnerAcceptanceTests.SupportOwnerHandoffsCreateOnlyAuthoritativeSalesPaymentsAndCrmObjects`: a real fulfilled Sales order is created through Sales API and converted from Support into one Requested SalesReturn; Payments creates one Requested RefundReview with no refund rows; CRM creates one Support-sourced Lead. Replay, concurrent CRM execution, invalid source/scope rejection, and fabricated Support completion rejection are asserted against PostgreSQL.
- Sales authorization recovery is implemented and verified on the disposable stack: the `sales` seed role now receives the manifest's order/return/history permissions, while administrator receives the full Sales fixture permissions. A durable isolated Sales order was created through the API and read/confirmed/fulfilled as the seeded Delta sales identity; the under-scoped office boundary remains covered by the existing Support/API authorization acceptance.
- Support owner context scope enforcement now rejects mismatched or missing `legalEntityId`/`customerPartyId` values for `returns`, `refunds`, and `crm` handoffs before invoking an owner capability. The existing quality/service handoff acceptance and the isolated Sales authorization acceptance pass after this correction; the dedicated Sales Return/Payments/CRM owner acceptance also passes on the disposable seeded stack.
- Frontend/Product acceptance and HD39–HD46 UX gates remain outside this backend mission; backend HD23/HD45 evidence is complete.
- Architecture remains expected at 22/23 because of the pre-existing repository-structure violation in `backend/Modules/Analysis/AnalysisBackgroundWorker.cs` and `AnalysisRepository.cs`; those unrelated files remain untouched.
- Persistent `todir` is untouched. Its pre-existing checksum mismatch for `expenses-forward-fix-runtime-audit-privileges.sql` remains outside this mission.

## Next executable action

Rerun the affected module regressions and final backend gates after the last source change, inspect persisted owner outcomes, then commit/push. Keep frontend/Product acceptance and the unrelated Analysis architecture baseline explicitly separate.
