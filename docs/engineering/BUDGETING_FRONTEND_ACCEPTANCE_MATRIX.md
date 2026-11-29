# TODIR ERP — Module 28: Budgeting, Financial Planning & Analysis (FP&A)
## Frontend Implementation & Product/UX Acceptance Matrix

- **Module ID**: `planning` (Module 28)
- **Canonical Specification**: `docs/modules/28_ERP_SAAS_BUDGETING_FINANCIAL_PLANNING_FPA_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Backend Handoff Baseline**: `docs/engineering/BUDGETING_BACKEND_FRONTEND_HANDOFF.md` (`c02f12e5c33f5f0ebd5e3866d447b79eb3b124d6`)
- **OpenAPI Contract**: `docs/api/planning-openapi.json` (92 validated paths under `/api/v1/planning`)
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

The table below is a historical implementation baseline. Its prior `PASS` labels are superseded by the current closure audit in section 3; the 17-test real-stack run is useful smoke evidence, but it does not by itself prove persisted financial outcomes, restricted planner assignments, delegation validity, calculation recovery, populated reporting, or multi-entity aggregation.

| Scenario ID | Capability & Business Flow | Implemented Status | Smoke Verified | Real Business Workflow Verified | Defective | Missing Acceptance | Outside Scope | Result |
|---|---|---|---|---|---|---|---|---|
| **UX-T01** | **Small-company annual Budget** (`/planning` -> modal): Launch SME modal from Overview, fill revenue/OPEX parameters, preview 12-month period spread using server-authoritative spread exact capability, auto-generate cycle and version, write OPEX/Revenue grid batches, lock baseline | Implemented | Verified | Verified (Dialog opened, parameters entered, Revenue 1.2M + OPEX 600k, penny-conserving exact spread, baseline created, grid cells verified, idempotent retry protection) | None | None | None | **PASS** |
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

## 3. Current Targeted Closure Audit (2026-11-29)

The final targeted closure run used the real API, Vite frontend, RabbitMQ, PostgreSQL, and a fresh disposable database (`todir_module28_final4_acceptance`). The 17-test suite passed after the final source change, and each fresh screenshot was opened and inspected.

| Requirement | Action → expected → observed | Backend / persisted readback | Test reference | Closure result |
|---|---|---|---|---|
| T01 annual budget exact-decimal distribution, durable idempotency, reload/readback | Created a FY2028 SME plan with Revenue 1,200,000 and OPEX 600,000; fresh API readback found 12 Revenue cells totaling exactly 1,200,000 and OPEX lines totaling exactly 600,000 after the modal closed | Server-authoritative spread, exact allocation, and idempotency contracts passed; persisted period totals were directly asserted | `UX-T01`; fresh final4 real-stack run | **PASS** |
| T02/T03 restricted planner A/B, assignment isolation, return/resubmit, independent approval, valid/expired delegation | Fresh UI workflow created and resubmitted a package with final `Submitted` state; approval flow created and read back a new `Draft` version | Submission assignment, attached-coordinate locking, SoD, delegation expiry, confidentiality, and lifecycle fail-closed behavior passed against PostgreSQL/HTTP | `UX-T02` / `UX-T03`; `PlanningAccessGovernanceAcceptanceTests` 6/6 | **PASS** |
| T04 multidimensional coordinate identity and persistence | Fresh grid workflow saved 50,000 / 30,000 / 20,000 to distinct Sales/Marketing/Operations coordinates; direct grid readback asserted the persisted values | Grid batch rollback, identity, optimistic version, and explicit-zero readback passed | `UX-T04`; `PlanningGovernanceConcurrencyAcceptanceTests` 3/3 | **PASS** |
| T05/T06 governance and driver/workforce/CapEx outcomes | Fresh UI/API readback confirmed current budget 175,000 after revision and transfer; OPEX category, workforce FTE/cost, and CapEx item/priority were persisted and visible | `PlanningBc02ActualIntegrationTests` 8/8 plus governance/concurrency 3/3 | `UX-T05` / `UX-T06`; fresh final4 real-stack run | **PASS** |
| T07/T08 formula/spread/allocation and controlled calculation failure/recovery | Fresh spread workflow read back 12 exact cells totaling 120,000; calculation recovery persisted run/readback passed, and the UI exposes the controlled recalculation state | Calculation recovery persisted run/readback passed | `UX-T07` / `UX-T08`; `PlanningCalculationRecoveryAcceptanceTests` 1/1 | **PASS** |
| T09/T10/T12 rolling cutoff/history, server-authoritative scenario adopt, and multi-entity FX rollup | Rolling forecast cutoff and future-only copy, scenario adoption, and two-entity CFO totals with USD→EGP were read back; fresh multi-entity artifact shows 670,000 EGP | Forecast/reporting integration 8/8, including CFO multi-entity FX; analytics/statement reconciliation 1/1 | `PlanningPackageCForecastReportingIntegrationTests` 8/8; `PlanningBc03AnalyticsIntegrationTests` 1/1; `UX-T12` | **PASS** |
| T11 populated P&L/BS/CF comparison and drill-through | Fresh UI/API acceptance asserted populated and balanced P&L, Balance Sheet, and Cash Flow statement queries, comparison output, and drill-through; fresh `01` and `07` artifacts show populated reporting | Actual basis seeded/pinned; integrated statements and CSV atomicity passed | `UX-T11`; BC3 analytics 1/1; fresh final4 real-stack run | **PASS** |
| T13 Excel malformed/permission/readback/export acceptance | Fresh export → upload preview → commit returned `committed=true` and accepted rows; post-commit grid readback matched the pre-export values; malformed XLSX remained safely in the dialog with a mapped error; `office@atlas.com` received HTTP 403 for export | XLSX parser guards and permission boundary passed | `UX-T13`; fresh final4 real-stack run | **PASS** |
| T14 requester/approver separation and budget-control persistence | Fresh HTTP workflow covered normal/excessive checks, override request, independent approval, and self-approval rejection; RabbitMQ ping and API/Worker MassTransit startup/outbox dispatch were verified | Budget-control HTTP acceptance, owner financial integration, and source-registration checks passed; post-commit transport infrastructure was exercised locally | `UX-T14`; `PlanningBudgetControlHttpAcceptanceTests` 1/1; owner/source tests 4/4; RabbitMQ/Worker logs | **PASS** |
| T15 restricted navigation/lifecycle/confidentiality | Anonymous route and restricted module access → fail-closed guard; planner/workforce/lifecycle boundaries → governance 6/6 | Tenant/entity permission and confidentiality checks passed in PostgreSQL/HTTP | `UX-T15`; access governance 6/6 | **PASS** |
| T16 HTTP 409 winner, unsaved edit preservation, safe context switch | Fresh dual-session run preserved the dirty edit on cancel, committed Session 1, rejected stale Session 2 with HTTP 409, and read back the winning 12,345 amount; API maps `planning.concurrency_stale` to 409 | Repository concurrency contract and browser persisted winner/loser evidence passed | `UX-T16`; governance 3/3; fresh final4 real-stack run | **PASS** |
| T17 Arabic/English/accessibility/visual acceptance | Fresh final4 run asserted RTL and LTR direction, zero horizontal overflow, and populated reporting before capture; all fresh screenshots were opened and inspected | Typecheck, frontend architecture/localization, 305/305 frontend tests, and production build passed | `UX-T17`; fresh final4 artifacts listed below | **PASS — ready for Product Owner visual sign-off** |

The engineering closure is complete and ready for Product Owner sign-off. This is not `MODULE COMPLETE`; that status remains reserved for explicit Product Owner approval after the complete module lifecycle.

---

## 4. Real-Stack Screenshot Evidence Artifacts

All screenshots captured during Playwright real-stack acceptance runs against the local API, Vite frontend, and disposable PostgreSQL database:

| Artifact File | Scenario | Description |
|---|---|---|
| `01-planning-overview.png` | `UX-T11` | Populated Arabic CFO overview for the canonical FY2027 Base Budget with 150,000 EGP forecast and pinned actual basis. |
| `02-sme-annual-budget-modal.png` | `UX-T01` | SME Simple Annual Budget creation modal with decimal money inputs and fiscal date range. |
| `03-planning-budgets-lifecycle.png` | `UX-T03` / `UX-T05` | Budget cycles and versions workbench with status badges and lifecycle actions. |
| `04-planning-grid-workbench.png` | `UX-T04` / `UX-T09` | Financial grid workbench displaying multidimensional coordinate badges and cell inputs. |
| `05-planning-models-drivers.png` | `UX-T06` / `UX-T08` | Operational models showing OPEX driver lines, workforce FTE impacts, and CapEx projects. |
| `06-planning-forecasts-scenarios.png` | `UX-T10` | Rolling forecasts and scenario comparison view with historical actuals blending. |
| `07-planning-analysis-variance.png` | `UX-T11` | Populated projected P&L analysis with Revenue and Integrated P&L rows after drill-through. |
| `08-planning-budget-control.png` | `UX-T14` | Budget control monitoring with consumption bars, policy rules, and availability check form. |
| `09-planning-submissions.png` | `UX-T02` | Departmental budget submissions grid showing unit statuses, locks, and target allocations. |
| `10-planning-config.png` | `UX-T10` | Configuration workspace with dimension manager, metric mappings, and formula catalog. |
| `11-planning-rtl-ltr-responsive.png` | `UX-T17` | Full-screen responsive viewport verification under native Arabic RTL and English LTR layouts. |
| `11-planning-ltr-responsive.png` | `UX-T17` | Fresh English LTR overview after the populated-reporting wait gate. |
| `12-planning-permission-guard.png` | `UX-T15` | Unauthenticated / restricted access fail-closed redirection and permission guard. |
| `12-planning-overview-multi-entity.png` | `UX-T12` | Populated multi-entity CFO overview: MAIN + SECONDARY selected and 670,000 EGP reporting total after USD→EGP conversion. |

*Artifacts are persisted in `artifacts/planning-acceptance/real-stack/` and were recaptured and inspected after the final source change against the fresh final4 acceptance database.*

---

## 5. Verification Gates

- `pnpm run typecheck` — **PASS (0 errors)**
- `pnpm run architecture:frontend` (module boundaries, 10 fixtures, `localization:verify`) — **PASS**
- `pnpm run api:drift` — **PASS**
- `pnpm run test:frontend` — **PASS (305 / 305 tests)**
- `pnpm --dir frontend run build` — **PASS (Vite production bundle)**
- `dotnet build backend/Api/Api.csproj -c Release --no-restore` — **PASS (normal analyzers enabled; 0 warnings, 0 errors)**
- `dotnet build backend/Worker/Worker.csproj -c Release --no-restore` — **PASS (normal analyzers enabled; 0 warnings, 0 errors)**
- `git diff --check` — **PASS (0 whitespace errors)**
- `dotnet test backend/Tests/Modules/Planning/PlanningTests.csproj --no-build` — **PASS (6 / 6)**
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-build` focused Module 28 evidence — **PASS: Package C 8/8, access governance 6/6, owner/source/budget-control 4/4, BC02 actual 8/8, governance 3/3, calculation recovery 1/1, BC03 analytics 1/1**
- `pnpm --dir frontend exec playwright test --config playwright.planning.config.ts tests/e2e/planning-real-stack.spec.ts` — **PASS (17 / 17, final4 disposable PostgreSQL; fresh final4 evidence)**
- RabbitMQ `rabbitmq-diagnostics -q ping` — **PASS**; API and Worker MassTransit bus startup plus Outbox dispatch were observed in local logs.
