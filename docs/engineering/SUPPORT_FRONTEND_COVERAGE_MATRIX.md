# Module 29 — Helpdesk & Customer Support: Frontend Coverage & Acceptance Matrix

- **Module ID**: `support` (Module 29)
- **Canonical Specification**: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Frontend Product & Design Spec**: `docs/engineering/SUPPORT_FRONTEND_PRODUCT_DESIGN.md`
- **Backend Baseline**: `f4962e131e29467db785ebb1aae0a3e54a811fa9` + fresh-DB `MigrationPriority` fix (`DbMigrator/Program.cs`), `/portal/context`, case filter params, and Support/Portal seed roles (`IdentitySeed.cs` / `SupportSeed.cs`).
- **Delivery Status**: `NOT COMPLETE — latest real-stack acceptance is blocked by browser-resource failure and an unrelated global TypeScript baseline error; Product Owner approval is not claimed`
- **Evidence note (2026-12-02)**: The PASS classifications below are historical evidence from the prior verified run. They are not fresh evidence for the current correction pass until the canonical disposable database, API, frontend, and screenshots are rerun and inspected successfully.
- **Current verification**: Backend CrossOwner acceptance passed independently (`5/5`) on a fresh seeded disposable database after the exact-customer Sales fixture correction. Support browser evidence is not green: the first current run reached `2/5`, then failed in the report-to-Knowledge continuation; a focused rerun reached report drill-through but failed later with browser resource errors. Fresh complete-suite proof and Product Owner approval remain outstanding.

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
| *Customer Portal* | `/support/portal` | بوابة دعم العملاء | Customer Support Portal | Authenticated Portal Principal (`/portal/context` + `support_portal_access_scope`) |

---

## 2. Honest Requirement-by-Requirement Reconciliation (HD01 – HD46)

Classification legend:
- **Real business journey accepted**: Executed end-to-end in Playwright against Release `Api.dll` and freshly initialized `todir_support_acceptance` PostgreSQL with real role accounts (`support-agent@atlas.com`, `support-supervisor@atlas.com`, `support-manager@atlas.com`, `portal-requester@atlas.com`).
- **Implemented + Browser-rendered**: Implemented in UI + API contracts and verified via unit tests / static gates / screen rendering; full owner mutation path or external provider depends on seeded owner documents or deferred commercial provider activation.
- **Explicitly deferred**: Deferred by canonical pack (`Live commercial WhatsApp/Email activation`).

| Requirement | Business Capability | Frontend / Backend Surface | Honest Evidence & Verification Status | Classification |
|---|---|---|---|---|
| **HD01–HD02** | Case core, canonical lifecycle (`New`, `Open`, `Resolved`, `Closed`, `Cancelled`, `Merged`), independent `WaitingOn` | `SupportOverviewPage`, `SupportInboxPage`, `SupportCaseWorkspacePage`, `ResolveCaseDialog`, `WaitingOnDialog` | Playwright `HD-ROLE-01` (as restricted `support-agent@atlas.com`): Create -> Reply -> Internal Note -> Waiting On -> Resolve | **Real business journey accepted** |
| **HD03–HD05** | Identity linking, categories, priority vs severity, queues, assignment, atomic claim | `SupportAdminPage`, `SupportCaseWorkspacePage`, `SupportInboxPage`, `SupportQueuesPage` | Playwright `HD-ROLE-01` & `HD-ROLE-02` & `HD-ROLE-03` (`support-supervisor`, `support-manager`) + `support-slice.test.ts` | **Real business journey accepted** |
| **HD06–HD08** | Timeline, customer reply vs internal note separation, resolution/closure, reopen, merge/split | `SupportCaseWorkspacePage`, `MergeSplitDialog` (searchable target case picker, zero GUIDs) | Playwright `HD-ROLE-01`: `timeline-customer-message` vs `timeline-internal-note` + reload draft preservation | **Real business journey accepted** |
| **HD09–HD10** | Omnichannel transport model & no-provider resilience | `SupportCaseWorkspacePage`, `SupportInboxPage` | Verified against Development Seed no-provider scenario; live commercial Meta/Twilio activation explicitly deferred | **Implemented + Browser-rendered** *(live external provider deferred)* |
| **HD11–HD14** | Portal/web intake, phone log, Customer 360 & typed business record references (zero GUIDs) | `Customer360Panel`, `PhoneInteractionDialog`, `CaseReferenceDialog`, `SupportPortalPage` | Playwright `HD-ROLE-01`, `HD-ROLE-02` (`Customer360Panel` tabs: Orders, Service, Cases) + `HD-PORTAL-01` | **Real business journey accepted** |
| **HD15–HD20** | SLA policies, business calendars, escalation operations, monitor & audited overrides | `SupportSlaPage`, `SupportOperationalRepository.ListSlaAtRiskAsync` (enriched with `caseNumber` & `subject`) | Playwright `HD-ROLE-03`: SLA Monitor execution & at-risk queue inspection | **Real business journey accepted** |
| **HD21** | Cross-module Service Request handoff & Quality Complaint handoff (complaint != NCR), authoritative owner references & live owner progress | `HandoffDialog`, `SupportCaseWorkspacePage`, `IServiceSupportHandoffCapability`, `IQualitySupportHandoffCapability` | Playwright `HD-ROLE-02`: displays `REQ-...` / Quality title + distinct `Owner Progress` badge (`New` -> `Triaged` live after owner transition & reload, zero shortened UUIDs) | **Real business journey accepted** |
| **HD22** | Sales Return handoff (select delivered order, authoritative remaining returnable qty check subtracting prior returns/requests, exact `SupportSalesReturnRequest`) | `HandoffDialog` (`returns` flow using `lookupSalesOrders` + `lookupSalesOrderReturnEligibility`), `SalesService.GetReturnEligibilityAsync` | Playwright `HD-ROLE-02` against seeded `SO-SUP-RET-01` (fulfilled 10, prior return 3): verifies remaining qty decreases (`before - 1 === after`) with `SO-SUP-RET-01` owner reference & live status + `SalesTests` (2/2) | **Real business journey accepted** |
| **HD23** | Payments Refund Review handoff (eligible customer payment, authoritative refundable balance & currency, review-only `Requested` state, lock-ordered concurrency & conversion integrity) & CRM Referral + Handoff Recovery | `HandoffDialog` (`refunds` & `crm` flows + `sessionStorage` draft lock), `PaymentsService.GetRefundEligibilityAsync`, `PaymentsRepository.CreateRefundReviewFromSupportAsync` | Playwright `HD-ROLE-02`: `PAY-SUP-REF-01` (`1500 EGP`) -> `RefundReview` `Requested`; interrupted handoff recovery after abort & reload without duplicate; PG concurrency/replay regression `SupportRefundEligibilityPreventsDoubleCountingConvertedReviewsAndEnforcesMutationInvariants` PASSED + `PaymentsTests` (24/24) | **Real business journey accepted** |
| **HD24–HD26** | Knowledge articles, versioning lifecycle, review/publish/retire, reply templates, Known Issues | `SupportKnowledgePage`, `SupportCaseWorkspacePage` quick KB insert | Playwright `HD-ROLE-03`: Create Article -> Review (`InReview`) -> Publish (`Published`) -> Retire (`Retired` / `متوقفة`) verified end-to-end | **Real business journey accepted** |
| **HD27–HD29** | Authenticated Customer Portal: `/portal/context`, auto-derived scope, create case, reply, S3/MinIO presigned upload + ClamAV malware scan + verified ready download, CSAT, KB visibility, real cross-customer isolation | `SupportPortalPage`, `SupportModule.cs`, `SupportPortalRepository.cs`, `IPlatformFileUploadCapability` (`CreateUploadIntentAsync` -> `CompleteUploadAsync` -> `VerifyReadyReferenceAsync` -> `CreateReadyDownloadAsync`) | Playwright `HD-PORTAL-01`: `portal-requester@atlas.com`, denied `/support`, create case, reply, 3-step S3 upload + ClamAV scan & signed MinIO download `portal-evidence.txt` (`X-Amz-Signature=`), CSAT submitted, published KB visible / retired excluded, `SECRET-INTERNAL-NOTE` absent, persisted `SUP-SEED-02` & internal attachment rejected (`403`/`404`) + `PortalAttachmentsEnforceMalwareScanningRestartPersistenceAndCustomerIsolation` (1/1) | **Real business journey accepted** |
| **HD30–HD33** | Reporting summary & drill-through (`casesCreated`, `openBacklog`, etc.) & fresh-DB initialization | `SupportReportsPage`, `DbMigrator/Program.cs` `MigrationPriority` | Playwright `HD-ROLE-03` (`casesCreated` drill-through) + fresh empty DB `todir_support_acceptance` (`DbMigrator -- --seed development`, 311 scripts) | **Real business journey accepted** |
| **HD34** | Legacy import preview (real Web Crypto SHA-256), validate, commit, reconciliation | `SupportAdminPage` | Playwright `HD-ROLE-03`: Load Sample Import -> Preview -> Validate -> Commit -> Reconcile (`zendesk` batch) | **Real business journey accepted** |
| **HD35** | Privacy controls (case picker, export, legal hold, redaction) & fail-closed authorization | `SupportAdminPage` | Playwright `HD-ROLE-03`: Enable Legal Hold -> Redact PII fails closed -> Release Hold -> Redact PII succeeds; fail-closed auth & portal isolation verified in `HD-PORTAL-01` | **Real business journey accepted** |
| **HD36–HD38** | Grounded AI assist (`Core IAIToolLayer`) — formatted prose (zero raw JSON), non-destructive draft insertion | `SupportCaseWorkspacePage`, `SupportModule.cs` | Playwright `HD-ROLE-01`: AI summarize runs without overwriting unsent reply draft; reload preserves draft | **Real business journey accepted** |
| **HD39–HD46** | Role-based journeys, Arabic RTL & English LTR toggle, responsive viewports, real-stack build | `support-real-stack.spec.ts`, `ar.ts` / `en.ts`, `localization:verify` | `pnpm run architecture:frontend`, `api:drift`, `test:frontend`, `build`, Playwright 5/5 passed (1.2m) | **Real business journey accepted** |

---

## 3. Verification Gates Summary
- `dotnet build backend/Api/Api.csproj -c Release -p:DisableApiPortCleanup=true`: **PASSED (0 Warnings, 0 Errors)**
- `dotnet test backend/Tests/Core/CoreTests.csproj -c Release --filter "FullyQualifiedName~PlatformFileUploadPolicyTests"`: **PASSED (7/7)**
- `dotnet test backend/Tests/Modules/Support/SupportTests.csproj -c Release -p:DisableApiPortCleanup=true`: **PASSED (8/8)**
- `dotnet test backend/Tests/Modules/Payments/PaymentsTests.csproj -c Release -p:DisableApiPortCleanup=true`: **PASSED (24/24)**
- `dotnet test backend/Tests/Modules/Sales/SalesTests.csproj -c Release -p:DisableApiPortCleanup=true`: **PASSED (2/2)**
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release -p:DisableApiPortCleanup=true --filter "FullyQualifiedName~SupportRefundEligibilityPreventsDoubleCountingConvertedReviewsAndEnforcesMutationInvariants"`: **PASSED (1/1)**
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release -p:DisableApiPortCleanup=true --filter "FullyQualifiedName~PortalAttachmentsEnforceMalwareScanningRestartPersistenceAndCustomerIsolation"`: **PASSED (1/1)**
- Fresh Empty DB Migration & Seed (`DbMigrator -- --seed development` on `todir_support_acceptance`): **PASSED (311 scripts, 0 manual SQL steps)**
- `pnpm run architecture:frontend` (10 boundary fixtures + `localization:verify`): **PASSED**
- `pnpm run api:drift` (64 API paths): **PASSED**
- `pnpm run test:frontend`: **PASSED**
- `pnpm --dir frontend run build`: **PASSED (`1.75s`)**
- `pnpm exec playwright test --config=playwright.support.config.ts`: **5 / 5 PASSED (`1.2m`)**
- Pre-existing unrelated TS baseline failure: `tsc --noEmit` in `frontend/modules/subledger/pages/collections-analysis-page.tsx(18)` has pre-existing external baseline errors unrelated to Module 29 (`modules/support/` has 0 TS errors).
- Visual Self-Review: Screenshots inspected in `C:/Users/IT/.gemini/antigravity/brain/11ce24c9-e66d-46b8-95e8-fa43b74dced8/support-acceptance/real-stack/` — **FINAL VISUAL SELF-REVIEW: PASS**.
