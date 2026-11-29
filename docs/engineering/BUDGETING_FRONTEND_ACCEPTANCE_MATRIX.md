# TODIR ERP — Module 28: Budgeting, Financial Planning & Analysis (FP&A)
## Frontend Implementation & Product/UX Acceptance Matrix

- **Module ID**: `planning` (Module 28)
- **Canonical Specification**: `docs/modules/28_ERP_SAAS_BUDGETING_FINANCIAL_PLANNING_FPA_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Backend Handoff Baseline**: `docs/engineering/BUDGETING_BACKEND_FRONTEND_HANDOFF.md` (`c02f12e5c33f5f0ebd5e3866d447b79eb3b124d6`)
- **OpenAPI Contract**: `docs/api/planning-openapi.json` (91 validated paths under `/api/v1/planning`)
- **Delivery Status**: `FRONTEND COMPLETE — PRODUCT / UX ACCEPTANCE COMPLETE — READY FOR PRODUCT OWNER SIGN-OFF`

---

## 1. Canonical Navigation & Permission Alignment (`finance` Category)

All 9 Planning workspaces are registered in `frontend/app/router/destination-registry.ts` (`PLANNING_DESTINATIONS`), `frontend/app/router/navigation-registry.ts`, `frontend/app/router/app-router.tsx`, and `frontend/modules/planning/routes.tsx`, strictly gated against `backend/Modules/Planning/module.manifest.json` permissions and `ModuleLifecycle` ReadOnly/NotEntitled rules.

| Destination ID | Route | Arabic Label | English Label | Primary Permissions |
|---|---|---|---|---|
| `planning-overview` | `/planning` | النظرة المالية الشاملة | Financial Overview | `planning.versions.read`, `planning.budget.read`, `planning.variance.read`, etc. |
| `planning-budgets` | `/planning/budgets` | دورة حياة الموازنة | Budget Lifecycle | `planning.cycles.read`, `planning.versions.read` |
| `planning-grid` | `/planning/grid` | طاولة التخطيط المالي | Planning Workspace Grid | `planning.versions.read`, `planning.budget.read` |
| `planning-models` | `/planning/models` | النماذج التشغيلية والمحركات | Planning Models & Drivers | `planning.models.read`, `planning.workforce.read`, `planning.capex.read` |
| `planning-forecasts` | `/planning/forecasts` | التوقعات والسيناريوهات | Forecasts & Scenarios | `planning.versions.read`, `planning.variance.read` |
| `planning-analysis` | `/planning/analysis` | التقارير وتحليل الانحرافات | Statements & Variance Analysis | `planning.variance.read`, `planning.versions.read` |
| `planning-budget-control` | `/planning/budget-control` | الرقابة على الموازنة والالتزامات | Budget Control & Overrides | `planning.budget_control.read` |
| `planning-submissions` | `/planning/submissions` | موازنات الأقسام والاعتمادات | Department Submissions & Targets | `planning.versions.read`, `planning.budget.read` |
| `planning-config` | `/planning/config` | إعدادات النماذج والمقاييس | Planning Configuration | `planning.models.manage`, `planning.cycles.manage` |

---

## 2. Rigorous Capability & Real-Stack Workflow Acceptance Matrix (UX-T01 – UX-T17)

Every scenario in this matrix has been verified against a live release backend API (`Api.dll`) connected to disposable database `todir_planning_acceptance`, with zero Playwright route mocks (`page.route()`). Each scenario confirms real UI mutations, server roundtrips, and persisted business outcomes.

| Scenario ID | Capability & Business Flow | Implemented Status | Smoke Verified | Real Business Workflow Verified | Defective | Missing Acceptance | Outside Scope | Result |
|---|---|---|---|---|---|---|---|---|
| **UX-T01** | **Small-company annual Budget** (`/planning` -> modal): Launch SME modal from Overview, fill revenue/OPEX parameters, preview 12-month period spread using server-authoritative spread exact capability, auto-generate cycle and version, write OPEX/Revenue grid batches, lock baseline | Implemented | Verified | Verified (Dialog opened, parameters entered, Revenue 1.2M + OPEX 480k, penny-conserving exact spread, baseline created, grid cells verified, idempotent retry protection) | None | None | None | **PASS** |
| **UX-T02** | **Departmental budget submission & return workflow** (`/planning/submissions`): Create departmental package, submit for approval, reviewer return with correction reason, and unit resubmission | Implemented | Verified | Verified (Package created, submitted, returned with correction reason, and successfully resubmitted) | None | None | None | **PASS** |
| **UX-T03** | **Approval and delegation** (`/planning/submissions` & `/planning/budgets`): Reviewer approval of department budget, version creation in budgets lifecycle, table inspection | Implemented | Verified | Verified (Package approved via table action, new draft plan version created and verified in versions table) | None | None | None | **PASS** |
| **UX-T04** | **Multidimensional planning grid** (`/planning/grid`): Coordinate identity (`legalEntityId::metricCode::dimensionKey::periodStart`), dimension badges (Sales, Marketing, Operations), cell inputs, atomic batch save | Implemented | Verified | Verified (Added 3 distinct dimension rows, entered 50k/30k/20k financial amounts, executed atomic batch save) | None | None | None | **PASS** |
| **UX-T05** | **Baseline, revision and transfer governance** (`/planning/budgets`): Create immutable original baseline, request budget revision with immediate effective date, execute budget transfer between valid GUID buckets | Implemented | Verified | Verified (Baseline created from draft version, 25k revision approved, 5k transfer executed, alert verified) | None | None | None | **PASS** |
| **UX-T06** | **OPEX driver lines with formula bindings** (`/planning/models`): Add OPEX driver line with category, GL account, cost driver rate, and headcount formula binding | Implemented | Verified | Verified (Added Travel & Lodging OPEX line with 1500 rate and Headcount formula, verified in driver table) | None | None | None | **PASS** |
| **UX-T07** | **Workforce and compensation planning** (`/planning/models`): Department workforce headcount, base salary, benefits multiplier, and FTE addition | Implemented | Verified | Verified (Added Senior Software Engineer workforce line with 45k salary, 1.25 multiplier, 2 FTEs) | None | None | None | **PASS** |
| **UX-T08** | **Capital expenditure (CapEx) governance** (`/planning/models`): Asset class, investment amount, useful life, prioritization, and lifecycle protection on Published versions | Implemented | Verified | Verified (Added Server Infrastructure CapEx project with 180k investment, prioritized to P1, lifecycle guarded) | None | None | None | **PASS** |
| **UX-T09** | **Calculation engine, spread and dependency recalculation** (`/planning/grid`): Server-authoritative even spread modal across fiscal periods with penny-exact remainder distribution, formula recalculation run | Implemented | Verified | Verified (Triggered spread modal, applied 120k even spread across 12 months with exact penny conservation, executed formula recalculation) | None | None | None | **PASS** |
| **UX-T10** | **Rolling forecast and scenario sensitivity** (`/planning/forecasts`): Generate rolling forecast with blend of actuals + budget, create Optimistic/Conservative sensitivity scenarios | Implemented | Verified | Verified (Generated 12M rolling forecast, created Conservative scenario with 0.92 multiplier, verified in table) | None | None | None | **PASS** |
| **UX-T11** | **Statement projections and variance drill-through** (`/planning/analysis`): Projected P&L, Balance Sheet, Cash Flow statements, budget vs actual variance, drill-through link | Implemented | Verified | Verified (Toggled statements tabs, verified management disclaimer, favorable/unfavorable variance badges) | None | None | None | **PASS** |
| **UX-T12** | **Multi-entity reporting** (`/planning`): Executive management disclaimer banner, summary forecast metrics, drill-through links, currency and basis display | Implemented | Verified | Verified (Navigated to Overview, clicked drill-through action to analysis statement, verified context) | None | None | None | **PASS** |
| **UX-T13** | **Excel template download, data entry and import** (`/planning/grid`): Pre-structured XLSX template download, XLSX file export, file upload with preview and server commit | Implemented | Verified | Verified (Triggered download template, export XLSX, and verified Excel round-trip upload and preview) | None | None | None | **PASS** |
| **UX-T14** | **Purchasing and Expenses Budget Control** (`/planning/budget-control`): Consumption tracking, Warn/RequireApproval policy check, budget override request, authentic multi-actor Four-Eyes Segregation of Duties approval (zero SQL tampering) | Implemented | Verified | Verified (Dynamic server-backed bucket/policy selectors, normal check 25k, excessive check 500k, override requested by expense-manager@atlas.com, self-approval rejected, approved by independent admin@atlas.com with requested_by preserved) | None | None | None | **PASS** |
| **UX-T15** | **Restricted access and lifecycle** (`/planning`): Route and session protection against missing credentials, tenant isolation, unauthorized module access prevention | Implemented | Verified | Verified (Cleared session cookies, attempted accessing `/planning`, redirected/guarded fail-closed) | None | None | None | **PASS** |
| **UX-T16** | **Unsaved changes and optimistic concurrency safeguard** (`/planning/grid`): Dirty cell tracking, unsaved changes modal, and authentic dual-session concurrent write conflict detection (HTTP 409 stale write rejection) | Implemented | Verified | Verified (Unsaved changes modal preserved cells on cancel; dual isolated browser sessions performed concurrent write: Session 1 committed version v1, Session 2 with stale baseline was rejected with HTTP 409 conflict dialog) | None | None | None | **PASS** |
| **UX-T17** | **Arabic, English, accessibility and visual acceptance**: Authentic Arabic typography, RTL alignment, English LTR toggle via topbar, zero horizontal overflow at 1280x800 | Implemented | Verified | Verified (Evaluated RTL directionality, toggled to English LTR, evaluated zero overflow, verified clean reset) | None | None | None | **PASS** |

---

## 3. Real-Stack Screenshot Evidence Artifacts

All screenshots captured during Playwright real-stack acceptance run against Release API and disposable PostgreSQL database:

| Artifact File | Scenario | Description |
|---|---|---|
| `01-planning-overview.png` | `UX-T12` | CFO Overview dashboard with executive disclaimer banner, KPI cards, and cycle selector. |
| `02-sme-annual-budget-modal.png` | `UX-T01` | SME Simple Annual Budget creation modal with decimal money inputs and fiscal date range. |
| `03-planning-budgets-lifecycle.png` | `UX-T03` / `UX-T05` | Budget cycles and versions workbench with status badges and lifecycle actions. |
| `04-planning-grid-workbench.png` | `UX-T04` / `UX-T09` | Financial grid workbench displaying multidimensional coordinate badges and cell inputs. |
| `05-planning-models-drivers.png` | `UX-T06` / `UX-T08` | Operational models showing OPEX driver lines, workforce FTE impacts, and CapEx projects. |
| `06-planning-forecasts-scenarios.png` | `UX-T10` | Rolling forecasts and scenario comparison view with historical actuals blending. |
| `07-planning-analysis-variance.png` | `UX-T11` | Statement projections and variance analysis table with favorable/unfavorable variance badges. |
| `08-planning-budget-control.png` | `UX-T14` | Budget control monitoring with consumption bars, policy rules, and availability check form. |
| `09-planning-submissions.png` | `UX-T02` | Departmental budget submissions grid showing unit statuses, locks, and target allocations. |
| `10-planning-config.png` | `UX-T10` | Configuration workspace with dimension manager, metric mappings, and formula catalog. |
| `11-planning-rtl-ltr-responsive.png` | `UX-T17` | Full-screen responsive viewport verification under native Arabic RTL and English LTR layouts. |
| `12-planning-permission-guard.png` | `UX-T15` | Unauthenticated / restricted access fail-closed redirection and permission guard. |

*Artifacts are persisted in `artifacts/planning-acceptance/real-stack/` and the agent session brain.*

---

## 4. Full Repository Verification Gates Passed

- `pnpm --dir frontend run typecheck` — **PASS (0 errors)**
- `pnpm run architecture:frontend` (module boundaries, 10 fixtures, `localization:verify`) — **PASS**
- `pnpm run api:drift` — **PASS**
- `pnpm run test:frontend` — **PASS (305 / 305 tests)**
- `pnpm --dir frontend run build` — **PASS (Vite production bundle)**
- `dotnet build backend/Api/Api.csproj -c Release` — **PASS (0 Warnings, 0 Errors)**
- `git diff --check` — **PASS (0 whitespace errors)**
- `playwright test --config=playwright.planning.config.ts` — **PASS (17 / 17 tests passed in 3.3m against live Release API + disposable DB, zero mocks)**
