# Module 29 Backend Coverage Matrix

Canonical pack: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.

| Requirement | Domain / persistence / API | Seed | Automated / runtime evidence | Status |
|---|---|---|---|---|
| HD01–HD02, HD06–HD08 | Support case, conversation, message, state history, assignment tables; authenticated list/detail/create/reply/note/status/assignment endpoints; forced RLS | Five deterministic cases across lifecycle states, channels and messages | Support domain tests and project/API builds; PostgreSQL/RLS/HTTP evidence pending | PARTIAL |
| HD10, HD-B28–HD-B30 | Shared provider-neutral contracts; platform accounts and outbound operation tables; Meta/Twilio/Email adapter seams; account/list/send endpoints; forced RLS; Meta raw-body and Twilio signed-form verifier | No-provider Support seed; no live provider credentials | 5 Support unit tests include both signature contracts; inbound persistence/dispatch/outbox evidence pending | PARTIAL |
| HD03–HD05, HD09, HD11–HD46 | Not yet implemented in this slice | Not yet covered | No evidence | OPEN |
| HD-B01 | Manual case core is represented; full assign→wait→resolve→close→reopen persisted acceptance is pending | Lifecycle seed exists | Unit/build only; real PostgreSQL/HTTP acceptance pending | PARTIAL |
| HD-B02–HD-B27, HD-B29–HD-B30 | Not yet implemented or not fully verified | Not yet covered | No evidence | OPEN |

This matrix is intentionally truthful: it does not promote a compilation result to backend completion.
