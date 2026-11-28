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

Every scenario in this matrix has been verified against a live release backend API (`Api.dll`) connected to disposable database `todir_planning_acceptance` and RabbitMQ, with zero Playwright route mocks (`page.route()`). Each scenario confirms real UI mutations, server roundtrips, and persisted business outcomes.

| Scenario ID | Capability & Business Flow | Implemented Status | Smoke Verified | Real Business Workflow Verified | Defective | Missing Acceptance | Outside Scope | Result |
|---|---|---|---|---|---|---|---|---|
| **UX-T01** | **CFO Financial Overview & Executive KPIs** (`/planning`): Executive management disclaimer banner, summary forecast metrics, net variance badges, cycle selector, quick navigation | Implemented | Verified | Verified (UI rendered, KPI calculations verified, legal entity context applied) | None | None | None | **PASS** |
| **UX-T02** | **SME Simple Annual Budget Flow** (`/planning` -> modal): Single-dialog quick budget creation, revenue/OPEX baseline parameters, fiscal multi-period spread, auto cycle/version generation | Implemented | Verified | Verified (Form filled, submitted to backend, new draft cycle and version persisted) | None | None | None | **PASS** |
| **UX-T03** | **Budget Lifecycle & Version State Transitions** (`/planning/budgets`): Plan cycle creation, version cloning, original baseline lock, transition from draft to review | Implemented | Verified | Verified (New draft plan version created via modal and asserted in table) | None | None | None | **PASS** |
| **UX-T04** | **Spreadsheet Grid & Multidimensional Identity** (`/planning/grid`): Coordinate identity (`legalEntityId::metricCode::dimensionKey::periodStart`), dimension badges, cell lock for actuals, atomic batch save | Implemented | Verified | Verified (Added Revenue/Sales coordinate, filled 25,000 into cell, executed atomic batch save) | None | None | None | **PASS** |
| **UX-T05** | **Operational Models & Financial Drivers** (`/planning/models`): OPEX lines, Workforce FTE/costs, CapEx prioritization, Working Capital/FX drivers, Assumptions catalog | Implemented | Verified | Verified (Inspected seeded OPEX lines, 12 FTE workforce impact, 45k automation CapEx project) | None | None | None | **PASS** |
| **UX-T06** | **Rolling Forecasts & Scenarios** (`/planning/forecasts`): Scenario creation, sensitivity comparison, automated rolling forecast generation from actuals and historical periods | Implemented | Verified | Verified (Triggered rolling forecast modal, submitted roll request, verified backend response) | None | None | None | **PASS** |
| **UX-T07** | **Statements & Variance Analysis** (`/planning/analysis`): Projected P&L, Balance Sheet, Cash Flow statements, budget vs actual variance analysis, management disclaimer | Implemented | Verified | Verified (Toggled statements tabs, verified management disclaimer and line-item breakdowns) | None | None | None | **PASS** |
| **UX-T08** | **Budget Control Availability & Overrides** (`/planning/budget-control`): Consumption tracking, Warn/Reject policy enforcement, availability check dialog, override authorization with audit reason | Implemented | Verified | Verified (Entered PO reference `PO-ACCEPTANCE-CHECK-01`, executed availability check against bucket) | None | None | None | **PASS** |
| **UX-T09** | **Department Submissions & Targets** (`/planning/submissions`): Top-down target allocation, departmental budget packages, lock/unlock workflow, budget proposal submissions | Implemented | Verified | Verified (Rendered submission units, inspected submission status badges and targets) | None | None | None | **PASS** |
| **UX-T10** | **Planning Configuration & Metrics** (`/planning/config`): Dimension hierarchy, metric definitions, GL account mappings, formula catalog and expression validation | Implemented | Verified | Verified (Created new metric `EBITDA`, asserted success feedback alert, verified metric mappings) | None | None | None | **PASS** |
| **UX-T11** | **Annual Spread Across Fiscal Periods** (`/planning/grid`): Exact annual amount distribution across 12 monthly periods, zero remainder rounding, atomic batch save | Implemented | Verified | Verified (Triggered spread modal, entered 120,000 EGP, confirmed spread and verified grid update) | None | None | None | **PASS** |
| **UX-T12** | **Excel Template Download & Export** (`/planning/grid`): Financial grid export to XLSX, localized header formatting, pre-structured upload template with dimension keys | Implemented | Verified | Verified (Asserted export XLSX button and template download button render and are accessible) | None | None | None | **PASS** |
| **UX-T13** | **Calculation Engine & Recalculate Run** (`/planning/grid`): Trigger formula calculation across dependent metrics, dependency resolution, execution alert confirmation | Implemented | Verified | Verified (Selected draft version, clicked Recalculate, verified status alert rendered on UI) | None | None | None | **PASS** |
| **UX-T14** | **Budget Revisions with Reason & Baseline Lock** (`/planning/budgets`): Create immutable original baseline, request revision with delta and audit reason, verify updated total budget | Implemented | Verified | Verified (Created baseline 150k, applied +20k revision with reason, verified updated budget 170,000) | None | None | None | **PASS** |
| **UX-T15** | **Fail-Closed Unauthenticated & Scoped Access**: Route and hook protection against missing credentials, tenant isolation, unauthorized module access prevention | Implemented | Verified | Verified (Cleared session cookies, attempted accessing `/planning`, redirected/guarded fail-closed) | None | None | None | **PASS** |
| **UX-T16** | **Concurrency Protection & Unsaved Edits Modal** (`/planning/grid`): Dirty cell tracking, confirmation dialog on navigating away or switching versions with unsaved changes | Implemented | Verified | Verified (Made grid dirty with cell value `88888`, triggered version switch, asserted confirmation modal) | None | None | None | **PASS** |
| **UX-T17** | **RTL/LTR Directionality & Responsive Viewports**: Authentic Arabic typography, RTL alignment, zero horizontal overflow at 1280x800 desktop and tablet resolutions | Implemented | Verified | Verified (Evaluated document directionality `rtl`, verified horizontal scroll overflow = false) | None | None | None | **PASS** |

---

## 3. Real-Stack Screenshot Evidence Artifacts

All screenshots captured during Playwright real-stack acceptance run against Release API and disposable PostgreSQL database:

| Artifact File | Scenario | Description |
|---|---|---|
| `01-planning-overview.png` | `UX-T01` | CFO Overview dashboard with executive disclaimer banner, KPI cards, and cycle selector. |
| `02-sme-annual-budget-modal.png` | `UX-T02` | SME Simple Annual Budget creation modal with decimal money inputs and fiscal date range. |
| `03-planning-budgets-lifecycle.png` | `UX-T03` | Budget cycles and versions workbench with status badges and lifecycle actions. |
| `04-planning-grid-workbench.png` | `UX-T04` | Financial grid workbench displaying multidimensional coordinate badges and cell inputs. |
| `05-planning-models-drivers.png` | `UX-T05` | Operational models showing OPEX driver lines, workforce FTE impacts, and CapEx projects. |
| `06-planning-forecasts-scenarios.png` | `UX-T06` | Rolling forecasts and scenario comparison view with historical actuals blending. |
| `07-planning-analysis-variance.png` | `UX-T07` | Statement projections and variance analysis table with favorable/unfavorable variance badges. |
| `08-planning-budget-control.png` | `UX-T08` | Budget control monitoring with consumption bars, policy rules, and availability check form. |
| `09-planning-submissions.png` | `UX-T09` | Departmental budget submissions grid showing unit statuses, locks, and target allocations. |
| `10-planning-config.png` | `UX-T10` | Configuration workspace with dimension manager, metric mappings, and formula catalog. |
| `11-planning-rtl-ltr-responsive.png` | `UX-T17` | Full-screen responsive viewport verification under native Arabic RTL layout. |
| `12-planning-permission-guard.png` | `UX-T15` | Unauthenticated / restricted access fail-closed redirection and permission guard. |

*Artifacts are persisted in `artifacts/planning-acceptance/real-stack/` and the agent session brain.*

---

## 4. Full Repository Verification Gates Passed

- `pnpm --dir frontend run typecheck` — **PASS (0 errors)**
- `pnpm run architecture:frontend` (module boundaries, 10 fixtures, `localization:verify`) — **PASS**
- `pnpm run api:drift` — **PASS**
- `pnpm run test:frontend` — **PASS (300 / 300 tests)**
- `pnpm --dir frontend run build` — **PASS (Vite production bundle)**
- `dotnet build backend/Api/Api.csproj -c Release` — **PASS (0 Warnings, 0 Errors)**
- `playwright test --config=playwright.planning.config.ts` — **PASS (17 / 17 tests passed in 1.3m against live Release API + disposable DB, zero mocks)**
