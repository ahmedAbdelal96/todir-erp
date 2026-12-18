# TODIR — Enterprise Operational Excellence
## Master development plan and responsibility-routing design

**Revision:** 0.7 — EOE-P1-01 and EOE-P2 closure recorded; approved accessibility deferral preserved.
**Historical baseline:** 2026-12-09, source SHA `7232f5688a14e103cc023b6eb3969eabe80de55a`.
**Product direction:** deepen existing ERP capabilities; pause new commercial modules for this program. Preserve existing module ownership and MVP decisions. Proposed home: `docs/engineering/ENTERPRISE_OPERATIONAL_EXCELLENCE_MASTER_PLAN.md` (reconcile with current repository docs before committing).
**Scope:** EOE-P1-01 and EOE-P2 closure are historical and complete. P3–P7 and unrelated module work remain out of scope pending separate authorization.

## Current execution status — 2026-12-17

**EOE-P1-01: COMPLETE within the approved mission scope.** Work remains uncommitted on dev; unrelated Enterprise Analysis, Inventory, Construction, Real Estate Development, and platform changes are preserved. No module-completion, deployment, commit, or push claim is made.

**EOE-P2: COMPLETE within the authorized scope.** Reused the accepted P1 Platform responsibility, notification, Inbox/Outbox, shell, localization, and acceptance foundation. Support remains the accountable owner of case assignment, queues, and case lifecycle. Team visibility uses current queue membership and scoped read permission; read access did not grant assignment or resolution authority. The approved comprehensive manual screen-reader deferral remains recorded separately below.

P2 closure evidence (2026-12-17): current-schema seeded acceptance passed multi-role recipient deduplication and independent membership state, Support cancellation/reassignment/stale-action behavior, manager read/action separation, entity/tenant isolation and permission revocation, session expiry/context switching/cross-tab cache removal, and the populated Arabic team-work browser journey. The final corrected browser run is `artifacts/test-results/eoe-p101/eoe-p2-browser-closure-r2/20261217T213650532Z-537b4927/`; English/mobile captures wait for the actual work item and settled loading state. The focused team authorization/cleanup run is `artifacts/test-results/eoe-p101/eoe-p2-team-auth-cleanup/20261217T212821113Z-d8cc06ee/`. The 500-item Support report and route metrics, comparisons to existing P1 budgets, and screen-reader deferral are reconciled in `docs/engineering/enterprise-operational-excellence/ACCEPTANCE_AND_VERIFICATION_MATRIX.md`. Independent review's fixture-cleanup finding was corrected and reverified. The runner verified disposable database and RabbitMQ cleanup. No commit or push was made.

Required backend, database, migration, security, worker/broker, authorization/recovery/concurrency, 500-item API performance, and browser evidence is reconciled in the EOE-P1-01 acceptance matrix and execution checkpoint. The final SPA route instrumentation passed 1/1 on the isolated seeded stack and records cold/warm readiness, document/resource transfer, API requests, dynamic chunks, and bundle costs. No completed backend or migration scenario was repeated in the final frontend batch.

**Product Owner accessibility decision (2026-12-17):** the Product Owner reports personally hearing the screen reader. Comprehensive manual screen-reader acceptance is explicitly deferred to the final platform accessibility phase. Unexecuted navigation, notification, My Work, dialog, validation, and focus scenarios are not recorded as passing.

R17 is closed within the approved P1 performance oracle: 500-item workload, 50 samples per endpoint, p50/p95/p99, declared latency budgets, HTTP error observations, database command counts and query plans, measured worker recovery lag, previously proven bounded fan-out/recovery, and frontend route/bundle evidence. All three API p95 budgets passed and 150/150 sampled API responses returned HTTP 200. No separate requests-per-second or provider fan-out-rate budget was set for P1; no such rate is claimed as measured or passed.

Broader untested scenarios retain their explicit PARTIAL/DEFERRED status in the matrix. P2 closure applies only to its authorized scope and does not declare any module complete. Comprehensive manual screen-reader acceptance remains deferred to the final platform accessibility phase under the Product Owner's decision. P3–P7 work requires separate authorization.

## Historical execution snapshot — 2026-12-16

EOE-P1-01 is authorized and in progress on the live `dev` checkout at current HEAD `95805cc9175aef0a1e7e9a5b9f5a7795c6f0689b`; the local implementation is uncommitted and no push has been made. Enterprise Analysis, Inventory, Construction, Real Estate Development, and other concurrent work remain preserved. Original R01–R18 identities remain restored in `docs/engineering/enterprise-operational-excellence/ACCEPTANCE_AND_VERIFICATION_MATRIX.md`.

Gate 0 transaction, owner-registry, authenticated Purchasing API, and Worker outbox dispatch evidence passed before responsibility-aware authorization was added; decision-path and event-recovery oracles must be rerun against current source. Gates 1–3 have source implementation for effective-dated Platform individual/pool responsibility, decision-time policy/permission checks and shared serialization, responsibility audit history, canonical individual/pool seed assignments, transactional Purchasing approval-request outbox, idempotent recipient-specific notification persistence and APIs, unread filtering/cross-tab invalidation, owner-derived bounded My Work, and Arabic/English notification/My Work/responsibility surfaces. Fresh source gates: Backend.sln Debug and Release builds PASS (0 warnings/errors), focused Core responsibility/owner tests PASS (21/21), and frontend TypeScript typecheck PASS. The full solution test command was stopped after repeated external dependency failures: ArchitectureTests 22/23 (the existing Construction/RealEstate persistence violation), IntegrationTests 8 passed / 264 failed / 32 skipped, and SeedData tests 5 passed / 4 failed; the failures reported unset RabbitMQ/PostgreSQL connection configuration or unavailable PostgreSQL at port 15432. The current Docker service is stopped. No running project Development database credentials were available; no unknown database was modified. Migration/seed/API/Worker acceptance, broker recovery, browser/RTL/mobile/accessibility, cross-tab runtime proof, upgrade compatibility, security negatives, and 500-item performance measurements remain open. EOE-P1-01 remains `NOT COMPLETE`; no module completion is claimed. See the in-place checkpoint and matrix.

## 1. Product objectives and non-goals

Make TODIR reliable and efficient for ordinary Arabic-market business users: clear ownership of work, actionable alerts, secure contextual navigation, minimal data entry, trustworthy financial and inventory information, and predictable exception recovery. The same codebase must support a small company with overlapping responsibilities and a multi-entity business with distributed teams. No per-customer forks, second approval engine, second IAM/HR structure, parallel transport layer, general-purpose workflow designer, new microservices, or speculative infrastructure. Prioritize correcting existing mandatory gaps over expanding module count. Never imply that a proposed feature is present merely because a document describes it.

Read root `AGENTS.md`, scoped backend/frontend manuals, `PRODUCT_ENGINEERING_PRINCIPLES.md`, relevant module packs and the applicable architect skills before implementation. Existing code is evidence of behavior, not authority over approved requirements. Reconcile both with real-stack acceptance. Preserve unrelated concurrent changes and pin each mission to a fresh SHA.

## 2. Evidence register: inspected code versus unresolved proof

All paths below are relative to the pinned source SHA unless explicitly marked earlier inspection. Link pattern: `https://github.com/ahmedAbdelal96/todir-erp/blob/7232f5688a14e103cc023b6eb3969eabe80de55a/<path>`. The OpenAPI correction is committed separately at `4d98df82` and changes documentation only.

| ID | Source | Observed behavior / limitation | Required next proof |
|---|---|---|---|
| E01 | `backend/Core/Authorization/Authorization.cs` lines 5–43; `AuthorizationStore.cs` lines 42–88 | Permission scopes are Tenant, LegalEntity, Branch. Subject loader joins active membership, active identity and roles; role assignment is scoped. No independent warehouse scope in this enum. | Verify all resource guards and revocation under runtime identity; distinguish responsibility from authorization. |
| E02 | `backend/Core/Identity/IdentityModels.cs`; `backend/DbMigrator/Database/bootstrap/hr-schema.sql` lines 6–29, 240–267, 1197–1219 | Employee may link to membership; effective-dated employment assignment includes manager employment; onboarding tasks can have assigned membership. | Find approved owner capabilities for membership/employee/manager resolution; extend only when necessary; HR must remain optional for Inventory etc. |
| E03 | `backend/DbMigrator/Database/bootstrap/inventory-schema.sql` lines 3–41; `backend/Modules/Inventory/Repositories/InventoryRepository.cs` lines 29–40 | Warehouse has nullable branch and legal entity; basic warehouse definition/insert has no assigned manager. Product profile has no reorder threshold in inspected base definition. | Check all forward migrations, planning policies and existing owner capabilities before deciding whether new assignment or reorder configuration is required. |
| E04 | `backend/Modules/Inventory/Controllers/InventoryModuleExtensions.cs` lines 185–195 and receipt endpoints | WarehouseAccessAsync resolves the branch when present, otherwise legal entity; resource-based permission checks are not warehouse responsibility assignment. | Test same-branch warehouses, branchless warehouses, source/destination transfers, revocation, cost visibility and owner API access. If business needs warehouse-level *access restriction*, make separate approved security design; a responsibility record is not an ACL. |
| E05 | `backend/Modules/Inventory/module.manifest.json` line 35; `InventoryRepository.cs` lines 1282, 1338, 1677 | Stock events already exist. Transfer event examples contain transfer/operation/status/quantity; do not assume complete routing context. | Trace event producers, transaction commits, payload versions, source/destination and trusted owner lookup; no direct cross-module reads. |
| E06 | `backend/Core/Services/NpgsqlPlatformApprovalCapability.cs` lines 9–39; `platform-kernel-forward-fix-approval-workflow.sql`; `platform-kernel-forward-fix-z-approval-delegation.sql` | Existing request supports owner/version/policy, Pending/Approved/Rejected, no explicit assigned approver column in inspected creation schema; decision uses owner-specific permission switch and checks requester != decider. Delegation path exists. | Inspect full current migrations and each caller; test delegation validity, branch coverage, current authorization and owner transaction consistency. Remove implicit default routing for unknown owner through approved contract, not a parallel engine. |
| E07 | `backend/Modules/Purchasing/Services/PurchasingService.cs` lines 36–52; `PurchasingRepository.cs` lines 13,37,72; `purchasing-schema.sql` | Purchase order and requisition workflows exist; purchase order policy has approval threshold. | Trace requisition vs order, actual assigned decision responsibility, currency/amount policy, cancellation, version and owner outcome. |
| E08 | `backend/Core/Services/NotificationServices.cs` lines 66–152 | Claims Pending only; sets Sending; failure becomes Failed. New UUID per enqueue. | Reproduce crash after claim, retryable failure, uncertain external result, missing sender, cancellation and concurrency. |
| E09 | `backend/Worker/ExpensesNotificationConsumer.cs` lines 28,46,49; `ProjectsNotificationConsumer.cs` lines 22–23 | New UUID per notification; enqueue and Inbox mark are separate calls. Whole source event copied to payload; recipient strings employee/user. | Reproduce redelivery duplicate and partial recipient fan-out. Establish safe allowlisted content and typed membership resolution. |
| E10 | `frontend/app/workspace-home-page.tsx` | Static launchpad cards in inspected page; not a personal work queue. | Verify route reachability, permission filtering and other module dashboards, then reuse design system rather than build duplicate shell. |
| E11 | Earlier inspected SHA `49b2c326219a001cddccc7d0826790075ca5a984`: `docs/adr/communication-foundation.md`, `backend/Shared/Contracts/CommunicationContracts.cs` | Approved Communication boundary owns external accounts, provider operations and delivery evidence; Notification owns intent/recipients/preferences/in-app lifecycle. | Re-read current ADR/contracts before mission; prove actual provider wiring, no duplicated sender or credential storage. |
| E12 | Earlier inspected same SHA: `frontend/app/shell/app-shell.tsx`, `command-palette-registry.ts`, `use-session-activity.ts`; `backend/Tests/Integration/NotificationIntegrationTests.cs` | Shell inspected had no notification match; command palette handles navigation/actions; explicit activity hook; notification integration uses RecordingSender. | Re-read current shell/routes/DI/worker wiring; test real PostgreSQL + authenticated browser; do not claim real provider delivery from fake sender. |

Unverified: exhaustive code inventory, every module lifecycle/event, all migration overlays, warehouse assignment/threshold elsewhere, production CI status for current SHA, existing go-live/printing/search/reporting depth. Previous Inventory Operational Excellence checkpoint was NOT COMPLETE at earlier SHA; reconcile latest checkpoint and affected tests before building routing on top of it. These are investigation items, not assertions of absence.

## 3. Core domain decision: responsibility is not permission

- Identity authenticates; Membership identifies tenant-specific person; Roles/Permissions authorize; scope constrains access. Responsibilities identify business accountability; owner workflows identify current actionable work. Preferences affect optional delivery only. None grants new permissions.
- Use explicit existing owner assignment first (e.g. project task assignee, support case owner), then configured responsibility for the workflow/resource, then an explicitly configured eligible fallback/team. Do not choose everybody with a permission, infer from job title or guess the administrator. No recipient => durable routing exception and safe admin visibility, not broadcast. No default escalation across entity boundaries.
- Represent responsibility with a governed assignment contract, not a duplicate HR hierarchy. Inventory owner validates warehouse and product resource; purchasing owner validates buyer/category if supported; HR owns effective manager and employee links. Platform may coordinate generic membership assignments or policy metadata if discovery proves a shared source is needed. Store facts in one owner only; owner-scoped links use stable typed resource references; validate tenant/entity/branch consistency and effective dates. No arbitrary SQL/event expressions or free-text recipient IDs.
- Proposed responsibility keys: warehouse.operations, stock.replenishment, purchase.approval, finance.review, etc. These are examples, not finalized manifest keys. Use a registered catalogue per owner and approved scope kinds. Prefer a responsible team for pooled work and a named primary for individual work. Primary/backup/escalation are explicit; delegation is time-limited and scoped. Never grant permissions through assignment UI.
- Routing source can be direct assigned membership, owner-defined team, resource responsibility, eligible policy approver or verified HR manager (when HR operational). For small companies, setup wizard can explicitly assign a single eligible person to several duties; no mandatory HR purchase. A company with no manager link needs explicit workflow policy, not fabricated HR data.
- Resolve a deterministic candidate set by tenant, entity, branch/resource, active assignment, policy version, current identity/membership and current permission. At equal specificity ambiguous exclusive assignment => configuration error; a configured pool may legitimately have several eligible members. More-specific rule overrides defaults only within authorized scope. Multiple matching paths to one membership => dedupe. Define missing/invalid configuration handling per event.
- Revalidate before notification display and external delivery, before deep-link and before action. Scope comes from owner data, not browser selections or payload supplied by caller. RLS is tenant defense, not sufficient branch/entity authorization. A branchless warehouse follows trusted legal-entity scope; do not infer arbitrary branch. Deny invalid/unknown owner/resource. After transfer/revocation suppress unauthorized content and remove pending action, retain protected audit evidence. Previously delivered external information cannot be recalled; use minimal content.

## 4. Inventory and purchasing reference scenarios

| Trigger | Owner truth | Proposed audience | Action/notification behavior |
|---|---|---|---|
| Product master created | Catalog | Configured catalog steward, only if review required | Not a receipt; do not notify warehouse merely because a product exists. |
| Product inventory profile enabled | Inventory | Relevant configured warehouse/team only if actionable | Not a movement or physical stock increase. |
| Receipt committed | Inventory (Purchasing owns purchase document) | Warehouse receiver/manager or buyer as policy dictates | Routine receipts optional/digest; no self-notification unless mandatory. Pending receipt may be a work item, completed receipt is information. |
| Stock drops to reorder threshold | Inventory/replenishment owner after discovery | Warehouse responsible membership and assigned buyer as configured and authorized | One open exception per product+warehouse+policy identity, no new alert for every movement while low; buyer owns replenishment action. |
| Transfer awaiting receipt | Inventory | Destination receiving team | Source dispatch and destination receipt are distinct; no work for unrelated warehouses. |
| Count discrepancy awaits approval | Inventory | Assigned approver or eligible pool per owner policy | Separation of duties and current state/version checks; one decision. |
| Purchase requisition awaiting approval | Purchasing/Platform Approval | Policy-selected approver or eligible team | Requester cannot approve own request when prohibited. Decision through owner command; duplicate concurrent action fails safely. |

Reorder rule is not yet approved implementation: find owner of threshold, UOM, warehouse/entity level, eligible stock definition and pending supply. Baseline candidate: use owner-authoritative available/forecast metric defined by approved policy, not arbitrary sum or raw on-hand. Define threshold entry `<= threshold`, recovery/hysteresis, rule versioning, backdated movements, reservation/status changes, returns, transfers, scheduled reconciliation, policy edits, and disabled products/warehouses. Evaluate after commit and coalesce repeated events. Resolve condition only when authoritative business metric recovers; creating a PO is not automatically recovery. Migrate existing state without sending a flood; initial exceptions reviewed by policy.

## 5. My Work, approvals and notifications: separate concepts

**My Work** shows actions a person currently owns or may claim from an explicitly configured team. **Notifications** are information or reminders, possibly linked to those actions. **Manager view** shows authorized subordinate/team work, never implies authority to execute it. **Dashboard** shows trustworthy summaries and exceptions. Do not convert each alert or draft into a task. A task already completed must leave pending work even if its notification is unread. Reading/dismissing a notification never approves, posts, closes or cancels the business document.

Owner adapter contract (conceptual; existing interfaces must be reconciled): `ListActionableWork(context, filters, cursor)`, `ResolveCurrentState(reference)`, `ResolveRecipients(event, policy)`, `ResolveAuthorizedDestination(reference, membership)`. Owner returns minimal typed reference, action kind, resource version, scope, assignment/claim semantics, due date, priority, safe label and permitted next action. Only registered owner can create actionable work for its domain. My Work query/projection is derived; use owner APIs/ports, not direct tables. Select bounded fan-out versus durable projection based on measured volume and freshness; projection must reconcile against owner state and cannot authorize a mutation. No universal task table that copies business lifecycle by default.

Assignment lifecycle: eligible pool vs named assignee, claim/reassign, effective delegation, overdue escalation, expiry/cancellation, owner completion, reassignment on staff changes. Pool items explicitly labeled; do not show as a personal assigned task until claimed unless policy intentionally allows any eligible approver to act. Atomic owner claim/decision and expected resource version ensure no double processing. At final action recheck assignment/policy, separation of duties, current permissions and lifecycle. Do not blindly route via existing fallback `expenses.approve` for unknown owner. Preserve purchasing/expenses/planning approval truth and existing owner-specific flows; generalize capability only after caller audit. Keep history of assignment, policy version and decisions; no unauthorized read of other people's work.

UX: default My Work filters assigned to me / available to my team / overdue; separate for manager and information-only notifications. Group by action, clear due date, source, scope and next action; no raw IDs. Current selected company/entity/branch explicit, cross-scope summary only with authorized switch and disclosure. Empty/unassigned/no-access/stale/loading/error states distinct. Keep role-based widgets optional and permission-filtered, not hard-coded job title dashboards.

## 6. Notification architecture and reliability

Reuse Platform Kernel, existing Outbox/RabbitMQ/Inbox and Communication Gateway. No direct vendor calls from business module. Proposed logical records: intent, membership recipient (read/ack), channel delivery, attempt/evidence link, policy/template version, preferences. Existing `platform.notification` and `notification_delivery` require additive migration/backfill and compatibility analysis; names not prescribed. Communication transport owns external operation status/evidence, not duplicated provider state. In-app notification is durably available on commit; external provider acceptance is not device delivery or read. Do not expose sensitive raw event payload, secrets, salary or customer information in email/push preview. Localize Arabic/English using safe typed template variables and validated destinations.

Persist source event identity plus stable semantic occurrence and recipient keys (e.g. tenant+owner+event/condition+policy/event kind+membership), independent channel operation key. Enforce unique constraints. Atomic inbox/result transaction where supported or durable idempotent write before acknowledgment with resumable recipient fan-out. Leases + claim/fencing token, bounded retry/backoff, explicit permanent failure and uncertain outcome, durable reconciliation and observability. A crashed stale worker cannot finalize a newer claim. External retries reuse operation key; do not promise exactly-once network delivery. Replay and backfill avoid duplicate or obsolete notices. Fair tenant batches, bounded pages and indexes, no long transaction during external IO. Policy changes/versioning and retention reviewed. Essential security notices cannot be silenced by optional preferences; mandatory channel choice requires an approved policy.

Web: implement authenticated durable list, unread count, mark read/bulk read and authorized destination first. Polling fallback (bounded, visibility-aware), then decide SSE after deployment/load/session tests; realtime hints never authoritative, never renew session, close on expiry or context change. Avoid Redis expansion absent measurement/ADR. Mobile contract future-safe but no native app dependency; push/device registry and email provider activation separately gated. No live vendor credentials or production exposure in local tests.

## 7. Program roadmap and release gates

Each phase: inspect actual code and runtime, reconcile approved requirement, write coverage/decision register, implement within approved scope, run tests after last relevant change, inspect real UI, fix and retest. Priorities adjust for verified security/financial defects. No new module mission in this program. No phase can be labeled COMPLETE while mandatory acceptance rows remain open.

| Phase | Detailed work | Entry/exit evidence |
|---|---|---|
| P0 Enterprise gap audit | Fresh SHA and CI; trace all existing modules from manifest, migration, endpoints, owner contracts, UI routes, event producers, tests and runtime; competitor workflow benchmark against official docs (Egypt/Arabic + global); classify gap as missing, partial, proven, deferred or unknown. Audit existing inventory/analysis closure and current settings/role/approval/communication code. | Per-capability evidence matrix with paths, runtime evidence, business impact, decision owner, dependency, effort/risk and required gates. Prioritized release scope. No estimated coverage percentages without denominator. |
| P1 Responsibility and reliability | Reconcile IAM/HR/owner assignment and resource scope; policy routing design; Inventory/Purchasing reference paths; notification storage compatibility, lease/idempotency, safe templates and delivery semantics; approval responsibility audit. | Approved ADRs and schemas/contracts, migration/upgrade compatibility, cross-tenant and same-branch proofs, crash/retry tests, no duplicated owner truth. |
| P2 My Work + notification UX | Implement owner adapter/assignment routing for reference workflows, durable in-app list/read, eligible pooled work, manager view and setup UX; integrate App Shell. | Real browser + PostgreSQL/API/Worker, roles and scope, read versus action, concurrent completion, permission revocation, Arabic/English mobile, session expiry. |
| P3 Existing module integration | Integrate actual high-value events/actions across existing modules in prioritized groups; reconcile each owner workflow and condition, explicit no-notification policy for routine events. | Each source manifest/event/owner/action/permission/seed/UX/test row closed or explicitly deferred by Product Owner. |
| P4 Operational productivity | Audit and improve search (not just command palette), documents/printing, related record history, saved filters, safe batch actions, shortcuts and data-entry effort. | Measured workflows, data privacy/permission and print correctness, no parallel records. |
| P5 Management experience | Role-based workspace and actionable exception/reporting views; integrate existing Analysis only after its acceptance; drill to source and distinguish incomplete data. | Verified source denominators and financial reconciliations, role filtering, no fabricated KPIs, meaningful time-to-action improvement. |
| P6 External channels/mobile | Extend approved Communication transport and device contracts when needed, privacy, credentials, push/deep link/revocation; verify provider sandbox/live activation separately. | Delivery evidence and unknown-state recovery; no promise of real-world delivery absent actual evidence. |
| P7 Enterprise acceptance | Real multi-entity/branch seed companies, small business and larger-team journeys, concurrent users, failure recovery, migrations, backup/restore and performance. | Full relevant suite + real-stack journeys + Product Owner acceptance. External environment gates explicitly outstanding if unavailable. |

P0 is the next executable mission, not a license to implement P1–P7 blindly. It must produce a validated work backlog and first vertical slice spec; the roadmap is living, versioned and evidence-led. Do not ask Product Owner for ordinary engineering decisions; surface only materially unresolved business/security/legal/architecture choices and continue independent work.

## 8. Acceptance matrix for first reference slice (required, not executed)

| ID | Oracle |
|---|---|
| R01 | Two warehouses in same branch, different assigned memberships: only intended eligible member receives targeted alert/work. Both may still read both if existing permissions allow; separate access restriction test if approved. |
| R02 | Same member assigned multiple roles/scopes => one notice per semantic occurrence; independent company membership never shares read state. |
| R03 | User with permission but no responsibility receives no targeted work; assigned but unauthorized member receives nothing sensitive, configuration error visible only to authorized admin. |
| R04 | Branchless warehouse, cross-entity, transfer source/destination and disabled resource are correctly resolved or denied. |
| R05 | No HR module => explicitly configured responsibilities work; HR manager link effective dates, no manager, suspended/offboarded membership and delegation expiry handled safely. |
| R06 | Product creation != physical receipt; routine receipt respects policy; only committed transaction emits notice. |
| R07 | Threshold crossing once; repeated movements while low dedup; recovery and later recurrence correct; reservation/transfer/reversal/backdated changes and initial seed reconciliation tested against owner metric. |
| R08 | Crash after claim, after recipient insert before ack, mid fan-out and concurrent retry => no permanently stranded items or duplicate logical records; fencing rejects old worker. |
| R09 | Provider transient/permanent/unknown, broker down/up, repeated provider callback: honest durable state; in-app available independently. |
| R10 | Purchase/adjustment approval named vs pool; wrong actor denied; requester separation; simultaneous approvals one effect; stale version rejected. |
| R11 | Read notification does not complete work; cancellation/decision elsewhere removes pending work and resolves obsolete reminder; audit preserved. |
| R12 | Reassignment/delegation transfers active work correctly; current permission revoked between list and action or between enqueue and send => fail closed. |
| R13 | Notification content and deeplink allowlist; no sensitive external payload, cross-tenant/entity/branch leaks, count leaks or permission enumeration. |
| R14 | Polling/realtime not human activity; session expiry/sign-out/tenant switch clears state; read sync across tabs. |
| R15 | Arabic RTL/LTR, mobile, accessibility, keyboard, empty/loading/error/no-access/stale, bounded paging, no mixed form/list, no fabricated data. | Executed Arabic/English responsive journeys, keyboard focus/return, required-reason validation, Axe, accessibility-tree and screenshot evidence are in the acceptance matrix. Comprehensive manual screen-reader acceptance is explicitly deferred by the Product Owner to the final platform accessibility phase; it is not passed in EOE-P1-01. |
| R16 | Forward upgrade from prior deployed schema preserves history and legacy event compatibility; rollback/forward repair and reprocessing policy proven. |
| R17 | P1-scoped performance evidence on disposable representative PostgreSQL: p50/p95/p99, declared API latency budgets, HTTP error observations, database command counts and query plans, worker recovery lag, bounded fan-out/recovery, and frontend cold/warm route costs. | Final13 500-item and final route evidence passes the approved P1 budgets. All 150 sampled API responses returned HTTP 200. No separate requests-per-second or provider fan-out-rate budget was approved for this mission; no such rate is claimed. |
| R18 | Setup simple for small company; many warehouses and bulk assignment for larger company; explain why recipient got item; admin audit; no manual mapping per SKU required by default. |

## 9. Mandatory mission handoff and tracking

For every requirement row maintain `requirement → source/owner → current code + SHA → gap → decision → DB → API/worker → seed → frontend → automated tests → runtime evidence → PASS/FAIL`. Mark unknown as unknown, N/A only with reason. Record exact commands, exit codes, scenario identities, SHA and limits; local evidence is not CI/production acceptance. Update checkpoint after meaningful work and before interruption. Independent review challenges default recipients, data leakage, stale work, duplicate facts, concurrency, performance and user effort. Product Owner validates real workflows, not acting as primary tester. Use repository-defined COMPLETE/BLOCKED/INTERRUPTED/NOT COMPLETE. No blanket completion based on green build.

## 10. Decisions to close during P0

1. Identify existing owner responsibility assignments and where a missing generic assignment fact should live; verify HR-independent routing and setup UX.
2. Confirm reorder policy owner/metric and warehouse ACL requirements; no new threshold or permission type until owner reconciliation.
3. Audit every approval caller and the exact decision/assignment/delegation/branch contracts; define owner-specific migration and separation of duties.
4. Select first production-worthy vertical slice: responsibility-aware Purchasing purchase-requisition approval plus durable in-app notification/My Work. Low-stock/replenishment is explicitly deferred until its owner, metric, threshold, and recovery policy are approved; no threshold exists in the current Inventory/Catalog/Purchasing/Planning source.
5. Decide notification mandatory/optional, escalation, retention and channel privacy by event type; define status transition tests and no-recipient handling.
6. Establish baseline and target performance/user-effort measurements; benchmark competitor flows from official current documentation, not marketing feature counts.
7. Reconcile existing docs and latest CI/operational checkpoints; commit versioned spec only after decisions and evidence are consistent.

**Historical P0 closure statement (2026-12-09): NOT COMPLETE.** Its claim that P1 implementation had not started was true at that date and is superseded by the current execution status above. Current mission evidence and remaining gates are in the EOE-P1 execution checkpoint and acceptance matrix.

## 12. EOE-P0-R1 closure register — 2026-12-09

This register records the historical 2026-12-09 P0 disposition and supersedes contradictory statements in the 2026-12-08 addendum. The current mission authorization and implementation status are recorded at the top of this plan.

| Closure item | R1 disposition | Evidence / remaining limit |
|---|---|---|
| Inventory source/test mismatch | Reconciled in the current source baseline | `7232f568`; full `Backend.sln` build passes 0 warnings/0 errors. The concurrent Inventory mission still owns its uncommitted files and remaining tests. |
| Inventory API contract drift | Corrected | `docs/api/inventory-openapi.json`, commit `4d98df82`; `api:contract` validates all nine OpenAPI documents and 46 Inventory paths. Endpoint behavior was not changed. |
| Analysis/build baseline | Corrected for source readiness | Full backend build passes with `MSBuildEnableWorkloadResolver=false`; this is not runtime or production evidence. |
| Runtime restoration | Partially proven | Disposable local stack is running; API `/health`, `/health/ready`, and `/health/live` on port 5089 return 200. Authenticated journeys and worker delivery remain unexecuted in R1. |
| Responsibility ownership | Closed as a design decision | Owner modules remain authoritative; platform coordinates typed routing metadata/results. Assignment never grants permission. See the routing design. |
| Approval routing | Historical P0 disposition; prerequisite corrected in P1-01 | Purchasing owns requisition state and commands; Platform Approval coordinates. The unknown owner fallback is now fail-closed; P1-01 verifies transaction, responsibility, and action behavior. |
| Replenishment | Explicitly deferred | No authoritative threshold/policy was found. The first mission does not invent low-stock semantics. |
| Notifications and My Work | Closed for first-slice direction | Durable in-app state and bounded polling first; external channels and realtime are deferred. Work remains owner-derived, not a universal duplicate task table. |
| Governance review | No new governance file required | Existing root/backend/frontend manuals and activated architecture skills already cover ownership, authorization, tenant isolation, bounded work, session safety, and evidence discipline. |
| Product acceptance | Open | R01–R18, current authenticated browser evidence, user-effort study, and performance budgets are not all proven. |

### R1 delivery boundary

P1-01 is the active implementation mission: `Responsibility-aware Purchasing purchase-requisition approval + durable in-app Notification/My Work`. Its source implementation is in progress and must not be confused with acceptance. It owns the smallest reusable contract: Purchasing exposes the requisition lifecycle and current resource/policy version; Platform Approval preserves decision/delegation integrity; Platform Notification/My Work stores durable recipient state and a bounded owner-derived work view; the frontend presents Arabic-first, RTL-safe, high-contrast work and approval states. Inventory receipt/transfer remains an existing owner capability and concurrent mission, while replenishment remains deferred.

### Evidence limits

This paragraph records the earlier 2026-12-16 attempt before the disposable acceptance runner was restored; at that snapshot no project runtime was started because credentials were unavailable and Docker was stopped. That evidence is superseded by the latest resumable real-stack acceptance: run `20261216T100115519Z-f7f60d76`, attempt `20261216T123549628Z-edff7953`, with 349 migrations, Development Seed, real PostgreSQL/RabbitMQ/API/Worker, and authenticated browser acceptance. See the execution checkpoint and R01–R18 matrix for exact outcomes and remaining gates. `PharmaCore.Api` on port 5080 remained untouched.

## 11. EOE-P0 historical execution addendum — 2026-12-08

This section records the historical P0 snapshot. The R1 closure register in §12 is the current index and supersedes any check result below that changed after the historical snapshot:

- `docs/engineering/enterprise-operational-excellence/CURRENT_STATE_AND_REPOSITORY_RECONCILIATION.md`
- `docs/engineering/enterprise-operational-excellence/MODULE_MATURITY_ASSESSMENT.md`
- `docs/engineering/enterprise-operational-excellence/ENTERPRISE_CAPABILITY_GAP_MATRIX.md`
- `docs/engineering/enterprise-operational-excellence/COMPETITOR_CAPABILITY_MATRIX.md`
- `docs/engineering/enterprise-operational-excellence/OPERATIONAL_RESPONSIBILITY_AND_WORK_ROUTING_DESIGN.md`
- `docs/engineering/enterprise-operational-excellence/NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md`
- `docs/engineering/enterprise-operational-excellence/DECISION_REGISTER.md`
- `docs/engineering/enterprise-operational-excellence/DEVELOPMENT_ROADMAP_AND_DEPENDENCY_GRAPH.md`
- `docs/engineering/enterprise-operational-excellence/ACCEPTANCE_AND_VERIFICATION_MATRIX.md`
- `docs/engineering/enterprise-operational-excellence/FIRST_IMPLEMENTATION_MISSION_SPECIFICATION.md`
- `docs/engineering/enterprise-operational-excellence/EXECUTION_CHECKPOINT.md`

### Reconciled findings

- The audit denominator is 29 canonical packs. Packs 04–29 have implementation evidence; packs 30–32 remain approved deferred scope.
- Analysis is current source/runtime/UI capability governed by `docs/enterprise-analysis/`, despite stale earlier evidence documents claiming otherwise.
- The frontend shell has command palette and context selectors, but no unified notification or My Work surface.
- Notification delivery and platform approvals exist as partial foundations, not complete enterprise work routing.
- Static architecture, database policy, migration policy, frontend architecture, localization, API drift, root TypeScript, and 321 frontend tests passed.
- At the historical SHA, OpenAPI contract validation failed for a missing Inventory lots GET path, the full build was constrained by AnalysisWorker memory, and runtime listeners were unavailable. R1 corrected the documentation drift and source-build result; see §12 and the current reconciliation document.

### Scope protection

Inventory source/test reconciliation is preserved as an audit finding and is not part of this documentation mission. P1–P7 were not started. The first implementation mission is specified only and is not executed. The checkpoint records the exact next action and evidence limitations.
