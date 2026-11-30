# Module 29 Backend Coverage Matrix

Canonical pack: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.

| Requirement | Domain / persistence / API | Seed | Automated / runtime evidence | Status |
|---|---|---|---|---|
| HD01–HD02, HD06–HD08, HD-B01 | Support case, conversation, message, state history, assignment tables; authenticated list/detail/create/reply/note/status/assignment endpoints; forced RLS; waiting-on, resolution, merge/split lifecycle | Five deterministic cases across lifecycle states, channels and messages | Authenticated PostgreSQL/HTTP acceptance 1/1; persisted assignment/history; split→merge acceptance; Support unit tests 8/8 | PASS for implemented manual core |
| HD09–HD10, HD-B28–HD-B30 | Shared provider-neutral contracts; platform accounts and outbound operations; Meta/Twilio/Email adapter seams; signed webhook endpoints; durable inbound/delivery events; Communication outbox and Support inbound projection consumer | No-provider scenario plus deterministic communication schema | Communication PostgreSQL acceptance 1/1 proves inbound/outbox dedupe, delivery monotonicity and Support thread/message dedupe | PARTIAL (live provider activation and broker runtime remain) |
| HD15–HD16 | Versioned SLA policies, calendars, case SLA snapshots, pause audit tables; deterministic business-calendar clock and pause/breach rules; idempotent case SLA allocation endpoint | One calendar and both scoped/default policies per seeded tenant | Support unit tests cover calendar/weekend, pause policy and breach state; authenticated API acceptance ensures a case SLA deadline is persisted; fresh migration+seed applied 294 scripts | PARTIAL (SLA pause/monitor worker pending) |
| HD19–HD20 | Versioned routing rules, queues, queue membership, capacity and Support-owned presence tables | Seeded Customer Care team and New / Unassigned queue | Fresh migration/seed schema proof; no routing API/runtime decision proof yet | PARTIAL |
| HD03–HD05, HD11–HD14, HD17–HD18, HD21–HD46 | Operational persistence/API foundations for external identities, typed case references, phone interactions, handoffs, Knowledge search, CSAT, known issues, categories and case relations; full workflows still open | Arabic/English delivery Knowledge articles, reply templates, known issue and category per seeded tenant | Support API acceptance now covers identity resolution, typed reference, phone log, quality handoff, CSAT, Knowledge search, merge/split; remaining workflows have no evidence | PARTIAL |
| HD-B02–HD-B27, HD-B29–HD-B30 | Not yet implemented or not fully verified | Not yet covered | No evidence | OPEN |

This matrix is intentionally truthful: it does not promote a compilation result to backend completion.
