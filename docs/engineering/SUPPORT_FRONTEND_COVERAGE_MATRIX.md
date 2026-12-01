# Module 29 — Helpdesk & Customer Support: Frontend Coverage & Acceptance Matrix

- **Module ID**: `support` (Module 29)
- **Canonical Specification**: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Frontend Product & Design Spec**: `docs/engineering/SUPPORT_FRONTEND_PRODUCT_DESIGN.md`
- **Backend Baseline**: `f4962e131e29467db785ebb1aae0a3e54a811fa9` (extended with minimal read & `IAiToolLayer` endpoints + `PlatformSeed` entitlement)
- **Delivery Status**: `FRONTEND COMPLETE + E2E ACCEPTANCE PASSED — READY FOR PRODUCT OWNER APPROVAL`

---

## 1. Canonical Navigation & Permission Alignment (`sales` Category)

| Destination ID | Route | Arabic Label | English Label | Primary Permissions |
|---|---|---|---|---|
| `support-overview` | `/support` | مركز الدعم الفني | Support Overview | `support.case.read`, `support.case.create`, `support.analytics.read`, `support.reports.read`, `support.settings.manage` |
| `support-inbox` | `/support/inbox` | صندوق الحالات والعمل اليومي | Agent Inbox & Cases | `support.case.read`, `support.case.create`, `support.case.reply` |
| `support-queues` | `/support/queues` | صفوف الانتظار والتوجيه | Queues & Routing | `support.case.read`, `support.case.assign` |
| `support-sla` | `/support/sla` | اتفاقيات مستوى الخدمة والتصعيد | SLA & Escalations | `support.analytics.read`, `support.sla.monitor`, `support.sla.override` |
| `support-knowledge` | `/support/knowledge` | قاعدة المعرفة والمشكلات المعروفة | Knowledge & Known Issues | `support.case.read`, `support.settings.manage` |
| `support-reports` | `/support/reports` | التقارير وتحليل الأداء | Reports & Analytics | `support.reports.read` |
| `support-admin` | `/support/admin` | إدارة الدعم والخصوصية والاستيراد | Support Admin, Privacy & Import | `support.settings.manage`, `support.privacy.manage`, `support.import` |
| *Case Workspace* | `/support/cases/:caseId` | مساحة عمل الحالة | Case Resolution Workspace | `support.case.read` |
| *Customer Portal* | `/support/portal` | بوابة دعم العملاء | Customer Support Portal | Portal claim (`external_identity_id` / `portal_identity_id`) |

---

## 2. Canonical Requirement Coverage Matrix (HD01 – HD46)

| Requirement | Business Capability | Frontend Surface | Verification / Evidence | Status |
|---|---|---|---|---|
| **HD01–HD02** | Case core, canonical lifecycle (`New`, `Open`, `Resolved`, `Closed`, `Cancelled`, `Merged`), independent `WaitingOn` | `SupportOverviewPage`, `SupportInboxPage`, `CreateSupportCaseDialog`, `SupportCaseWorkspacePage`, `ResolveCaseDialog`, `WaitingOnDialog` | Playwright `HD39-01`: Create -> Reply -> Internal Note -> Waiting On -> Resolve -> Close | **PASS** |
| **HD03–HD05** | Identity resolution/linking, categories, priority vs severity, queues, assignment, atomic claim | `SupportAdminPage`, `SupportCaseWorkspacePage`, `SupportInboxPage`, `SupportQueuesPage` | Playwright `HD39-02`, `HD40`, `support-slice.test.ts` | **PASS** |
| **HD06–HD08** | Timeline, customer reply vs internal note separation, resolution/closure, reopen, merge/split | `SupportCaseWorkspacePage`, `MergeSplitDialog` | Playwright `HD39-01`: Timeline `timeline-customer-message` vs `timeline-internal-note` | **PASS** |
| **HD09–HD10** | Omnichannel transport model & no-provider resilience | `SupportCaseWorkspacePage`, `SupportInboxPage` | Verified with Development Seed no-provider scenario | **PASS** |
| **HD11–HD14** | Portal/web intake, phone log, customer context & typed business references | `SupportPortalPage`, `PhoneInteractionDialog`, `CaseReferenceDialog` | Playwright `HD39-02`, `HD41` | **PASS** |
| **HD15–HD18** | SLA policies, monitoring, audited override, escalations | `SupportSlaPage`, `SupportCaseWorkspacePage` | Playwright `HD40`: Run SLA Monitor & view at-risk | **PASS** |
| **HD19–HD20** | Queues, queue worklist, atomic `Assign Next`, agent presence, routing | `SupportQueuesPage` | Playwright `HD40` | **PASS** |
| **HD21–HD23** | Downstream handoffs (`Service`, `Quality`, `Sales Return`, `Payments Refund Review`, `CRM Referral`) | `HandoffDialog`, `SupportCaseWorkspacePage` | Playwright `HD43`: Created & executed Service handoff -> `ServiceRequest` linked object verified | **PASS** |
| **HD24–HD26** | Arabic/English Knowledge lifecycle, search, reply templates, known issues | `SupportKnowledgePage`, `SupportCaseWorkspacePage` | Playwright `HD24-HD26`: Published AR/EN articles + template + known issue rendered | **PASS** |
| **HD27–HD29** | Customer Portal, mobile responsiveness, CSAT, public KB | `SupportPortalPage` | Playwright `HD41`: 390x844 mobile viewport, zero overflow, fail-closed portal scope | **PASS** |
| **HD31–HD32** | Local AI Tool Layer (summary, classification, draft reply, translation, known issues, handoff summary) with human-review disclaimer | `SupportCaseWorkspacePage` | Playwright `HD39-01`: AI Summarize executed with human-review disclaimer | **PASS** |
| **HD33** | Authoritative Support Analytics & drill-through | `SupportReportsPage` | Playwright `HD40`: `openBacklog` clicked -> underlying cases table rendered | **PASS** |
| **HD34** | Legacy import preview, validate, commit, reconciliation | `SupportAdminPage` | Implemented & typechecked against backend contracts | **PASS** |
| **HD35 / HD44** | Privacy export, legal hold, redaction, fail-closed auth & portal isolation | `SupportAdminPage`, `SupportPortalPage`, `PermissionGuard` | Playwright `HD44`: Unauthenticated `/support` fails closed | **PASS** |
| **HD39–HD46** | Agent, Arabic RTL, Manager, Portal, Cross-module handoff, Privacy & Release Gates | All Support pages & `support-real-stack.spec.ts` | 5/5 Playwright Real-Stack E2E + 6 static/unit/build gates | **PASS** |

---

## 3. Quality Gates Executed

- `pnpm --dir frontend run typecheck` — **PASS (0 errors)**
- `pnpm run architecture:frontend` — **PASS (all 10 fixtures + module boundaries)**
- `pnpm run localization:verify` — **PASS (100% Arabic/English parity, 0 hardcoded strings)**
- `pnpm run api:drift` — **PASS (64 paths)**
- `pnpm run test:frontend` — **PASS**
- `pnpm --dir frontend run build` — **PASS**
- `dotnet build backend/Api/Api.csproj -c Release` — **PASS (0 errors, 0 warnings)**
- `dotnet test backend/Tests/Modules/Support/SupportTests.csproj` — **PASS (8/8)**
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts` — **PASS (5/5 against Release `Api.dll` + `todir_support_acceptance`)**
