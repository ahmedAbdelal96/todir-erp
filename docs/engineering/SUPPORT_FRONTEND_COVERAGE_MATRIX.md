# Module 29 — Helpdesk & Customer Support: Frontend Coverage & Acceptance Matrix

- **Module ID**: `support` (Module 29)
- **Canonical Specification**: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Frontend Product & Design Spec**: `docs/engineering/SUPPORT_FRONTEND_PRODUCT_DESIGN.md`
- **Backend Baseline**: `f4962e131e29467db785ebb1aae0a3e54a811fa9` + fresh-DB `MigrationPriority` fix (`DbMigrator/Program.cs`), `/portal/context`, case filter params, and Support/Portal seed roles (`IdentitySeed.cs` / `SupportSeed.cs`).
- **Delivery Status**: `MODULE 29 COMPLETE — Product Owner approved documented MVP scope on 2026-12-04`
- **Evidence note (2026-12-02)**: The redaction flow now uses the shared informed-confirmation dialog, with Arabic/English copy and cancel/confirm coverage. Current source typecheck, localization, API drift, Support slice tests, and production build passed. Unrelated work was preserved.
- **Accepted product SHA**: `9db7ff125f75e26d74132e25a1d3b65e62eb0f3b`.
- **Current synchronized dev**: `1bef37afeb353d1f6d373a5127d82ccb9f87afa9` (final localization assertion pin plus unrelated Analysis corrections preserved).
- **Current verification**: Run [#27](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47220776401) passed on immutable candidate `9db7ff125f75e26d74132e25a1d3b65e62eb0f3b`: Support real-stack acceptance, JSON/NDJSON/CSV import, stale-batch rejection, privacy, portal security, resource navigation, and all mandatory quality gates. Artifact: [module-29-acceptance-9db7ff125f75e26d74132e25a1d3b65e62eb0f3b](https://api.github.com/repos/ahmedAbdelal96/todir-erp/actions/artifacts/15782791640), digest `sha256:c1d8ea905009f932fc17c35090197f3f184c6f91b22e7ebb0cc0104907689223`. Product Owner confirmed inspection and acceptance of the required Arabic RTL, English LTR, desktop/mobile, and workflow screenshots in the artifact. Live commercial provider activation remains deferred.
- **Evidence reconciliation note**: The strengthened legacy-import assertions verify persisted source identity and reconciliation counts (`sourceCases=1`, `imported=1`, `skipped=0`, `errors=0`) for JSON, NDJSON, and CSV. A historical JSON parsing HTTP 500 was not reproducible from the available run evidence; current client parsing rejects malformed input before the API and backend business validation maps to an expected 400. It is retained as a diagnostic note, not overstated as a passing negative-path test.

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
| **HD24–HD26** | Knowledge articles, versioning lifecycle, review/publish/retire, reply templates, Known Issues | `SupportKnowledgePage`, `SupportCaseWorkspacePage` quick KB insert | Fresh split `HD-ROLE-03B` completed article creation and review -> publish -> retire | **Real business journey accepted** |
| **HD27–HD29** | Authenticated Customer Portal: `/portal/context`, auto-derived scope, create case, reply, S3/MinIO presigned upload + ClamAV malware scan + verified ready download, CSAT, KB visibility, real cross-customer isolation | `SupportPortalPage`, `SupportModule.cs`, `SupportPortalRepository.cs`, `IPlatformFileUploadCapability` (`CreateUploadIntentAsync` -> `CompleteUploadAsync` -> `VerifyReadyReferenceAsync` -> `CreateReadyDownloadAsync`) | Playwright `HD-PORTAL-01`: `portal-requester@atlas.com`, denied `/support`, create case, reply, 3-step S3 upload + ClamAV scan & signed MinIO download `portal-evidence.txt` (`X-Amz-Signature=`), CSAT submitted, published KB visible / retired excluded, `SECRET-INTERNAL-NOTE` absent, persisted `SUP-SEED-02` & internal attachment rejected (`403`/`404`) + `PortalAttachmentsEnforceMalwareScanningRestartPersistenceAndCustomerIsolation` (1/1) | **Real business journey accepted** |
| **HD30–HD33** | Reporting summary & drill-through (`casesCreated`, `openBacklog`, etc.) & fresh-DB initialization | `SupportReportsPage`, `DbMigrator/Program.cs` `MigrationPriority` | Run #27 `HD-ROLE-03A` PASS on the exact accepted SHA against the canonical disposable seed; report summary and drill-through were exercised | **Real business journey accepted** |
| **HD34** | Legacy import preview (real Web Crypto SHA-256), validate, commit, reconciliation | `SupportAdminPage` | Run #27 `HD-ROLE-03C` PASS for JSON, NDJSON, and CSV preview/validate/commit/reconcile, exact source and batch identity, exact reconciliation counts, and failed-preview stale-batch protection | **Real business journey accepted** |
| **HD35** | Privacy controls (case picker, export, legal hold, redaction) & fail-closed authorization | `SupportAdminPage` | Run #27 `HD-ROLE-03C` PASS: exact deterministic case, informed confirmation, cancellation, legal-hold prohibition, hold release, authorized redaction, and persisted audit outcome | **Real business journey accepted** |
| **HD36–HD38** | Grounded AI assist (`Core IAIToolLayer`) — formatted prose (zero raw JSON), non-destructive draft insertion | `SupportCaseWorkspacePage`, `SupportModule.cs` | Playwright `HD-ROLE-01`: AI summarize runs without overwriting unsent reply draft; reload preserves draft | **Real business journey accepted** |
| **HD39–HD46** | Role-based journeys, Arabic RTL & English LTR toggle, responsive viewports, real-stack build | `support-real-stack.spec.ts`, `ar.ts` / `en.ts`, `localization:verify` | Run #27 passed `HD-ROLE-01`, `HD-ROLE-02`, `HD-ROLE-03A`, `HD-ROLE-03B`, `HD-ROLE-03C`, `HD-RESOURCE-01`, `HD-PORTAL-01`, and `HD-LOCALE-01` on Linux; Product Owner accepted the fresh visual evidence | **Real business journey accepted** |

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
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts --grep HD-ROLE-01`: **PASSED (1/1, 25.2s)** on a fresh seed.
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts --grep HD-ROLE-02`: **PASSED (1/1, 51.6s)** after Inbox and handoff-copy corrections.
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts --grep HD-ROLE-03`: historical local run **FAIL** from Chromium resource exhaustion; superseded for release acceptance by Linux GitHub Actions run #23, where `HD-ROLE-03A`, `HD-ROLE-03B`, and `HD-ROLE-03C` **PASSED**.
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts --grep HD-PORTAL-01`: **PASSED (1/1)** after stabilizing the portal Knowledge search callback.
- `pnpm --dir frontend exec playwright test --config=playwright.support.config.ts --grep HD-LOCALE-01`: **PASSED (1/1, 21.7s)**.
- Current-worktree global TypeScript: **PASSED** (`pnpm exec tsc -p frontend/tsconfig.json --noEmit`).
- Run #27 is the current release evidence package: fresh screenshots, traces, Playwright report, service diagnostics, and the exact tested SHA are published as the run artifact and accepted by the Product Owner. Earlier Vite/Chromium resource failures remain historical and are not represented as current release results.

### Historical versus current evidence

The earlier `d7671d8...`, `8c8b4c2...`, and failed runs #24–#26 are retained as historical diagnostics. Run #27 is the current complete Linux acceptance result on the corrected candidate.

### Product Owner approval

On 2026-12-04, the Product Owner approved Module 29 within the documented MVP scope after reviewing Run #27 evidence, including Support overview, inbox, creation and resolution, Customer 360, referrals, recovery, supervisor queues, SLA, Knowledge, Reports, Administration, authenticated portal, secure attachments, Arabic RTL desktop/mobile, and English LTR. Commercial provider activation remains explicitly deferred.
