# Module 29 Backend Coverage Matrix

Canonical pack: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.

Evidence rule: compilation or registration alone is never marked PASS. PASS requires persisted behavior, focused tests, authenticated API acceptance, or a documented non-backend gate.

| Identity | Implemented backend behavior and persisted outcome | Evidence / acceptance | Status |
|---|---|---|---|
| HD00 | Module boundary, Platform-owned Communication boundary, tenant/RLS ownership, and Development Seed scope | 311-script disposable migration/seed run; architecture suite unchanged at 22/23 | PASS |
| HD01–HD02 | Support schema, case/conversation/message core, canonical lifecycle `New/Open/Resolved/Closed/Cancelled/Merged`, separate `WaitingOn`, immutable history, idempotency, RLS | Support API acceptance; Support domain tests; lifecycle migration and persisted history | PASS |
| HD03–HD05 | Identity resolution/linking history, categories, priority/severity, teams, queues, assignment and claim | Support API acceptance with persisted identity, triage, assignment, queue work and claim outcomes | PASS |
| HD06–HD08 | Timeline, state history, customer replies, internal notes, resolution/closure separation, follow-up reopen, split/merge relations | Support API acceptance and persisted message/history/relation assertions | PASS |
| HD09–HD10 | Provider-neutral Meta/Twilio/Email contracts, actual Meta/Twilio HTTP adapters, auth, text/template/media payloads, error classification, inbound normalization and signature verification | `CommunicationAdapterTests` 3/3; `CommunicationProviderAcceptanceTests` 1/1; official-provider-shaped HTTP simulations | PASS for implementation; live commercial activation deferred |
| HD11–HD14 | Portal/web intake and scoped portal identity, phone log, customer context references and source links | Authenticated portal Support API acceptance; persisted portal scope and source/reference tests | PASS |
| HD15–HD16 | SLA policies/calendars, deadline snapshots, independent waiting pause reason, breach history, completion and audited override | Support API SLA/monitor/override acceptance and Support domain tests 8/8 | PASS |
| HD17–HD18 | Policy resolution and escalation lifecycle | Authenticated Support API acceptance with persisted escalation and SLA policy result | PASS |
| HD19–HD20 | Required routing foundation, queues, preview/commit, queue worklist, atomic assign-next, presence/capacity | Support API acceptance; advanced skill optimization is not required Build Now scope | PASS for required foundation |
| HD21–HD22 | Support-to-Service and Support-to-Quality owner handoff contracts, replay-safe execution, owner-side persisted objects | Support API acceptance exercises both owner results and replay | PASS |
| HD23 | Sales return, Payments refund review, and CRM referral contracts, validation, owner persistence, replay identity and no direct Support-table ownership | `CrossOwnerAcceptanceTests`: concurrent Sales/Payments/CRM execution plus deterministic Sales+Payments and CRM owner-commit recovery; the Sales return consumes the full remaining returnable quantity, Payments creates no refund effect, and PostgreSQL asserts one owner object | PASS |
| HD24–HD26 | Knowledge lifecycle/search, customer/public visibility, reply templates/macros | Support API acceptance and seeded Arabic/English articles/templates | PASS |
| HD27–HD29 | Portal authorization, CSAT replay safety, known issues and portal privacy controls | Authenticated portal acceptance covers scope, knowledge, CSAT replay, hold/export/redaction | PASS |
| HD30 | SLA and Communication Worker automation, RabbitMQ Inbox/outbox replay and recovery state | Communication broker acceptance 2/2 and SLA monitor evidence | PASS |
| HD31–HD32 | Required local AI Tool Layer and assistance contracts with visibility, grounding, prompt-injection, audit and human-review guards | AI focused tests 7/7; no live external model claim | PASS for required local foundation |
| HD33 | Authoritative Support analytics summary and drill-through | Analytics acceptance in Support API class; persisted query results | PASS |
| HD34 | Legacy import preview/validate/commit/replay/reconciliation, provenance and unknown historical SLA | Import acceptance in Support API class | PASS |
| HD35 | Privacy export, legal hold, redaction, retention boundary and audit | Portal/privacy acceptance; legal hold blocks redaction | PASS |
| HD36 | Bounded queries and indexes | Source review plus bounded API/page-size behavior | PASS |
| HD37 | Observability/retry/uncertain provider outcome and Worker recovery seams | Communication status transitions, Inbox replay and uncertain transport handling | PASS |
| HD38 | Runbook and recovery documentation | Checkpoint and frontend handoff updated; enterprise-scale recovery certification remains separate | PASS for assigned backend documentation |
| HD39–HD43 | Backend portions of agent, manager, portal, omnichannel, and Service/Quality acceptance are covered by API, persistence, broker, portal, SLA and handoff tests | Existing authenticated API/Communication/portal evidence; frontend correction pass adds server-side inbox search/count, localized reports, Knowledge/admin/portal business wording, and portal author attribution; fresh real-stack rerun is still required after the correction pass | BACKEND PASS; frontend/Product Owner gate pending |
| HD44 | Privacy red-team backend boundaries | Tenant/RLS, portal scope, internal-note exclusion, legal-hold and redaction assertions | PASS |
| HD45 | Cross-module reconciliation boundaries | Three-owner authenticated API/PostgreSQL acceptance verifies authoritative owner references, tenant/entity/customer/source ownership, replay identity, concurrent convergence, Sales/Payments/CRM owner-commit recovery, terminal race protection, fabricated completion rejection, and no refund/ledger mutation | PASS |
| HD46 | Backend release gate | 311-script migration/seed, solution build, focused cross-owner and Support/Sales regressions, OpenAPI/architecture baseline and diff checks | PASS for backend scope; frontend/Product acceptance remains separate |
| HD-B01–HD-B27 | Backend-specific case, lifecycle, identity, queue, SLA, handoff, Knowledge, portal, privacy and analytics requirements | Covered by the corresponding HD rows and named acceptance tests above | PASS |
| HD-B28–HD-B30 | Shared Communication account management, capabilities, webhooks, delivery, outbound Worker, replay, retry, account enable/disable, and tenant isolation | Provider adapter 3/3 + persistence/provider acceptance 1/1 + broker acceptance 2/2; credential references only | PASS for backend implementation; live activation deferred |

### Explicit gate separation

- Backend acceptance: all rows marked PASS above, including the focused HD23/HD45 owner-integrity and recovery acceptance.
- Frontend acceptance: Arabic RTL screens, forms, list/detail UX, responsive behavior, and browser journeys.
- Product Owner acceptance: business wording, role workflow fit, and final human approval.
- External provider activation: Meta/Twilio/Email credentials and tenant policy; intentionally not claimed.
- Enterprise-scale certification: performance, disaster recovery, and model-quality certification; separately authorized work.

Development Seed evidence: disposable `todir_module29_continuation` applied or verified 311 ordered scripts from 29 manifests and reported `Development Seed Ready (version 2026-10-10)` for Atlas Trading and Delta Supplies, with five Support cases/conversations/messages per tenant and the no-provider scenario.
