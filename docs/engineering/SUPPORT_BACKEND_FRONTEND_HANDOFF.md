# Module 29 Backend-to-Frontend Handoff

This handoff documents the currently implemented backend slice; it is not a claim that the full Module 29 pack is complete.

## Implemented contracts

- `GET /api/v1/support/cases?status=&page=&pageSize=` lists tenant-visible cases with bounded page size (1–100).
- `GET /api/v1/support/cases/{caseId}` returns the case and its timeline. Internal notes are marked `Internal`; customer replies are marked `Customer`.
- `POST /api/v1/support/cases` requires `Idempotency-Key` and creates a case, conversation, first message and state-history row in one transaction.
- `POST /api/v1/support/cases/{caseId}/reply` and `/internal-notes` are separate commands and require `Idempotency-Key`.
- `POST /api/v1/support/cases/{caseId}/status` applies the small lifecycle (`Open`, `InProgress`, `Waiting`, `Resolved`, `Closed`) with explicit transition validation.
- `POST /api/v1/support/cases/{caseId}/assignment` writes an assignment history row.

## Shared Communication foundation

- `GET /api/v1/platform/communication/providers` exposes provider/channel/capability metadata.
- `GET /api/v1/platform/communication/accounts` and `PUT /api/v1/platform/communication/accounts/{accountId}` manage tenant-owned accounts. The request contains a credential reference, never a secret value.
- `POST /api/v1/platform/communication/send` persists an idempotent operation and returns `Failed` when an account is disabled or its adapter is unavailable. It does not claim delivery without provider evidence.
- Support must present manual case creation and internal workflows even when no account is configured. Live Meta/Twilio activation, signed webhook intake, and worker dispatch are pending implementation.

The platform also exposes deterministic verifier contracts for Meta `X-Hub-Signature-256` raw-body validation and Twilio `X-Twilio-Signature` signed-form validation. They are covered by unit tests; they are not yet wired to a durable inbound webhook endpoint.

Stable error codes include `support.idempotency_required`, `support.invalid_case_transition`, `support.case_not_found`, `communication.account_not_found`, `communication.account_disabled`, and `communication.database_unavailable`.

Required permissions are listed in `backend/Modules/Support/module.manifest.json`; the platform account endpoints use `platform.settings.read` and `platform.settings.manage`.
