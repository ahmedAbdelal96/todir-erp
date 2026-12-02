# Module 29 Backend-to-Frontend Handoff

> **Current acceptance note (2026-12-02):** Latest authorized baseline is `d7671d8fc08aa7b54a046d9ca143e7e28c0756d0`. Backend contracts and owner recovery remain accepted. Historical frontend acceptance passed `HD-ROLE-01`, `HD-ROLE-02`, `HD-PORTAL-01`, `HD-LOCALE-01`, and split `HD-ROLE-03B` on the prior baseline. Independent `HD-ROLE-03C` was then attempted with both Vite and compiled Vite preview; both reached authenticated shell/API calls but did not reach Admin readiness, and a later clean browser attempt failed with `spawn UNKNOWN` under a measured host snapshot of 343 processes and ~14.2 GB working set. Admin privacy/import, `HD-ROLE-03A`, `HD-RESOURCE-01`, and a complete serial run are therefore unverified on the latest baseline. RabbitMQ is restored locally and the API connected to `/erp-dev`. This document is not a Product Owner approval or `MODULE COMPLETE` declaration. Live commercial provider activation remains deferred.

This handoff is the verified backend contract for frontend implementation. It does not claim `MODULE COMPLETE`; live provider activation and Product/UX acceptance remain separate gates.

## Runtime and authorization

- Development API uses `DOTNET_ENVIRONMENT=Development`, `ASPNETCORE_ENVIRONMENT=Development`, `TODIR_DATABASE_CONNECTION`, and the local RabbitMQ variables `TODIR_RABBITMQ_HOST`, `TODIR_RABBITMQ_PORT`, `TODIR_RABBITMQ_USER`, `TODIR_RABBITMQ_PASSWORD`, and `TODIR_RABBITMQ_VHOST`.
- OpenAPI JSON is exposed at `/openapi/v1.json` in Development. The API uses tenant, membership, actor, module entitlement, and permission claims; backend authorization is authoritative.
- Support permissions include `support.case.read`, `support.case.create`, `support.case.edit`, `support.case.reply`, `support.case.internal_note`, `support.case.assign`, `support.case.resolve`, `support.case.close`, `support.analytics.read`, `support.reports.read`, `support.sla.monitor`, `support.sla.override`, `support.import`, `support.privacy.manage`, and `support.settings.manage`.
- Communication account management requires `platform.settings.read` or `platform.settings.manage`. Communication is Platform-owned and remains usable by authorized non-Support consumers; Support is not required for account management or transport persistence.
- Stable errors include `support.idempotency_required`, `support.invalid_case_transition`, `support.waiting_on_required`, `support.case_not_found`, `support.case_claim_conflict`, `support.portal_scope_denied`, `support.privacy_legal_hold_active`, `communication.account_not_found`, `communication.account_disabled`, `communication.account_capability_missing`, `communication.credential_unavailable`, `communication.provider_authentication_failed`, `communication.provider_rate_limited`, `communication.provider_transient_failure`, `communication.provider_send_uncertain`, and `communication.database_unavailable`.

## Support case contracts

- `GET /api/v1/support/cases?status=&customerPartyId=&search=&perspective=&agentId=&page=&pageSize=` returns `{ items, total }`: bounded, tenant-visible case summaries (including customer display name) and one authoritative matching count for `all`, `mine`, `unassigned`, `critical`, `open`, `resolved`, and `closed` perspectives. `mine` is derived from the authenticated actor; caller-supplied `agentId` does not override it.
- `GET /api/v1/support/cases/{caseId}` returns the case, ordered timeline, and metadata; message visibility is `Customer` or `Internal`. Metadata may include authorized `requesterContactName` and `assignedAgentName`; the frontend must distinguish an unavailable identity from an unassigned case and must never display internal identifiers.
- `POST /api/v1/support/cases` requires `Idempotency-Key` and creates the case, conversation, first customer message, and immutable creation history in one transaction.
- `POST /api/v1/support/cases/{caseId}/reply` and `/internal-notes` require `Idempotency-Key` and keep customer/internal content separate.
- `POST /api/v1/support/cases/{caseId}/status` accepts canonical lifecycle values `New`, `Open`, `Resolved`, `Closed`, `Cancelled`, and `Merged`. `WaitingOn` is not a lifecycle value: it is an independent reason on an `Open` case. Resolution fields are `ResolutionCode`, `ResolutionNotes`, and `PublicResolution`; closure is a later explicit transition.
- `POST /api/v1/support/cases/{caseId}/triage` sets category, priority, and severity snapshots. Assignment, claim, and route endpoints perform atomic assignment and preserve history.
- `POST /api/v1/support/cases/{caseId}/merge` records a `MergedInto` relation and moves the source to `Merged`; `/split` creates a new case and `SplitFrom` relation. Customer follow-up reopens `Resolved` or `Closed` to `Open` and preserves history.
- Case lists are page/pageSize bounded; timelines are ordered server-side. Mutating commands use idempotency keys and database concurrency/row locking where applicable.

## Queues, SLA, escalation, and customer context

- `GET /api/v1/support/queues`, `GET /api/v1/support/queues/{queueId}/work`, `POST .../assign-next`, and `POST /api/v1/support/agents/me/presence` expose queue worklists, atomic assignment, and presence/capacity.
- `POST /api/v1/support/routing/preview` is non-mutating; `POST /api/v1/support/cases/{caseId}/route` commits the selected queue/agent decision.
- SLA endpoints `POST .../sla/ensure`, `GET .../sla`, `GET /api/v1/support/sla/at-risk`, `POST /api/v1/support/sla/monitor`, and `POST .../sla/override` expose policy-resolved deadlines, pause-aware monitoring, historical breach evidence, and audited overrides.
- `POST /api/v1/support/cases/{caseId}/escalations` and `POST /api/v1/support/escalations/{escalationId}/status` manage escalation lifecycle.
- References, phone interactions, external-identity resolution, and identity linking are exposed under `/references`, `/phone-interactions`, `/external-identities/resolve`, and `/external-identities/{identityId}/link`.

## Knowledge, templates, portal, CSAT, privacy, analytics, and import

- Knowledge uses `/api/v1/support/knowledge/search`, `/knowledge/articles`, `/knowledge/articles/{articleId}/versions`, and version review/publish/retire endpoints. Templates use `/knowledge/templates`; known issues use `/known-issues` and `/known-issues/{issueId}/status`.
- Portal uses `/api/v1/support/portal/cases`, portal reply, ready-file attachment, attachment download, CSAT, and `/portal/knowledge/search`. Portal messages include an author type for clear customer/Support attribution. Portal access is claim-based plus tenant/party/site scope; internal notes never enter portal responses.
- Privacy uses `/api/v1/support/cases/{caseId}/privacy/export`, `/privacy/legal-hold`, and `/privacy/redact`. Legal hold blocks redaction and retention mutation; export records audit evidence and reflects redaction.
- Analytics uses `/api/v1/support/reports/summary` and `/api/v1/support/reports/{metricCode}/cases`; the frontend sends the same explicit UTC period to summary and drill-through. Import uses `/api/v1/support/imports/legacy/preview`, validate, commit, replay, and reconciliation endpoints with source hashes, provenance, idempotency, and explicit unknown historical SLA. The admin upload parses JSON arrays/envelopes, NDJSON, and CSV before preview; advanced JSON remains available only as an explicitly expanded option.

## Shared Communication contracts

- `GET /api/v1/platform/communication/providers`, `GET /accounts`, `PUT /accounts/{accountId}`, and `POST /send` expose provider metadata, tenant accounts, account updates, and idempotent outbound operations.
- Only credential references are stored or returned. Meta Cloud API uses bearer credentials and `/v20.0/{phone-number-id}/messages`; template, text, and media payloads are supported. Twilio WhatsApp uses Basic authentication, Message Resource form fields, approved `ContentSid` templates, and `MediaUrl`.
- Webhooks are `POST /api/v1/platform/communication/webhooks/{tenantId}/{accountId}/meta` and `/twilio`. Meta validates `X-Hub-Signature-256`; Twilio validates `X-Twilio-Signature`. Both normalize inbound text/media and deduplicate provider events; delivery callbacks are monotonic.
- The Worker consumes `CommunicationOutboundRequestedV1` through RabbitMQ and Inbox idempotency. HTTP transport failures remain `Unknown`/uncertain; provider authentication, rate-limit, transient, and rejected outcomes are classified separately. Provider activation still requires real tenant credentials and is not claimed here.

## Handoffs, automation, and AI

- Handoffs use `/api/v1/support/cases/{caseId}/handoffs`, `/handoffs/{handoffId}/status`, and `/handoffs/{handoffId}/execute`. Sales returns, Payments refund review, and CRM referral now have authenticated API/PostgreSQL acceptance. Support completion means only that the owner object was created: it does not mean a Sales Return was executed, a refund was paid, or a CRM opportunity/quotation was created. The status endpoint rejects client-fabricated `Completed` transitions; owner execution supplies the authoritative linked object.
- Return/refund/CRM contexts must contain exactly one case-matching `legalEntityId` and `customerPartyId`; ambiguous duplicate properties, malformed scope, cross-customer/source mismatch, invalid Sales product/UOM/source references, and excessive return quantity are rejected before owner persistence. Owner references are written only by owner execution; client status updates cannot provide linked-object fields, conflicting completion references fail, and late failure/cancellation cannot reopen a terminal handoff. Sales and CRM owner idempotency are serialized by PostgreSQL transaction advisory locks and Payments compares replay payloads before returning the existing review, so concurrent retries and interrupted completion recover without duplicate effects.
- SLA monitoring and Communication processing are Worker automation. Frontend must refresh authoritative operation/case state rather than infer completion from a queued state.
- The Core `IAiToolLayer` provides deterministic local summary, classification, grounded reply draft, Knowledge retrieval, translation suggestion, duplicate/known-issue suggestion, and handoff summary contracts with permission/source visibility, prompt-injection filtering, citations, audit metadata, and human-review flags. No external model activation or quality certification is claimed.

## Seed and verification

The disposable Development Seed provides two tenants, canonical admin accounts, five Support cases/conversations/messages per tenant, queue/SLA/routing scenarios, Arabic/English Knowledge, templates, known issue, portal identities/scopes/site/case, and the no-provider scenario. Fresh continuation verification applied 311 ordered scripts and reported `Development Seed Ready (version 2026-10-10)`. Cross-owner acceptance, Support/Sales regressions, provider adapter acceptance, Communication broker acceptance, AI tests, source-owner tests, build, RLS/security checks, and OpenAPI generation are backend release evidence; frontend/Product acceptance is separate.
