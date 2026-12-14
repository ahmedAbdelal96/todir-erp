# F0 Execution Checkpoint

## Scope

Authorized work: canonical adoption and engineering closure within F0, plus independently resolvable F0-A1–A4 foundation hardening. Construction and Real Estate Development implementation remains out of scope. Preserve the existing working tree and all operational source files.

## Completed and verified

- Starting commit: `249877aed3ffbb9207d500007cb7105d01e15c5e` on `dev`.
- Git ancestry: `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10` is the direct parent of the starting commit; current mission changes are on top of both. No reset, rebase, merge, or discard was performed.
- Existing working tree contains unrelated in-progress Inventory changes; none have been altered by this mission so far.
- The adoption package contains 16 source documents and `docs/SHA256SUMS.txt` contains 16 matching entries: 2 architecture documents, 2 sector Module Packs, 2 freeze/closure documents, and 10 research documents. All 16 SHA-256 values were recomputed and match. The earlier count of 14 was incorrect. The README, checksum manifest, operational workbooks, and this execution checkpoint are not source-package entries.
- Read the repository root, backend and frontend manuals; product principles; backend, frontend and Analysis skills; frontend profile; adoption README; Master Plan; Foundation Pack; Final Design Freeze; Final Closure dossier; and staged research inventory.
- Canonical module numbers 33 and 34 are present as staged candidate packs, and no numbering collision exists in `docs/modules/`.
- Reviewed accepted entitlement and lifecycle ADRs plus the navigation/access architecture decision.
- Amended the existing entitlement/activation and module-lifecycle ADRs with the authorized F0 enforcement and scope invariants; the lifecycle ADR explicitly records the missing durable production command owner.
- Focused source review confirms `platform.module_operation` exists in the bootstrap schema but has no production command-path consumer; `ModuleLifecycleService` stores operation progress only in memory.
- Read representative cited source evidence from `docs/files/**/191.xlsx`: third worksheet, D10=160, G10=2000, H10 formula `D10*G10` with cached value 320000; Q9=147.5, S9=450, T9=1, U9 formula `R9*S9*T9` with cached value 66375. This supports separate measurement/certification facts; it does not establish legal or accounting policy. No developer workbook was supplied.

## Findings / remaining

- F0-A1 source correction: lifecycle enforcement now loads only the highest-version snapshot through the tenant-scoped store and requires a valid signature before using it; effective-access projection applies the same signature check. The in-memory guard fails closed without a verifier and rejects stale or conflicting revisions. Focused unit and integration coverage was added but remains unexecuted.
- F0-A2 source correction: effective-access now validates requested legal-entity/branch scope and loads module instances for the active tenant/entity scope through a bounded query instead of the first 100 tenant rows. In-memory activation now resolves hard dependencies using the same entity-override-then-tenant-fallback precedence. A platform forward-fix adds partial unique indexes and scope-shape validation so tenant-scoped instances cannot duplicate around PostgreSQL `NULL` uniqueness. Direct lifecycle state precedence still needs runtime evidence.
- F0-A3: implemented the Platform Kernel activation/go-live command path in `ModuleLifecycleCommands.cs`, using the existing lifecycle service, signed latest entitlement store, RLS-scoped instance/dependency reads, idempotency identity in `platform.module_operation`, per-instance PostgreSQL advisory locking, persisted lifecycle progress, process-restart replay with a stable operation ID, current-entitlement revalidation inside the final serializable commit transaction, transactional operation/audit outcomes, and authenticated `platform.module.activate` + fresh-MFA endpoints. The module instance remains inaccessible while final entitlement verification is pending. Durable contributors must implement the recoverable contributor contract; legacy contributors fail closed on this command path. The forward-fix adds operation progress/lease/attempt/result fields. Unit coverage checks stable operation identity and progress callbacks on retry. API, database, concurrency, and process-restart verification remain unexecuted; do not mark A3 complete yet.
- F0-A4: no manifest or hard dependency edge changed. Existing tests cover ordinary core defaults, explicit paid-module activation, active access, read-only history, lifecycle status restrictions, and navigation authorization. A focused compatibility regression was added to `ModuleAndPlatformServiceTests`; it has not run because MSBuild cannot resolve the installed SDK's workload locator SDKs.
- Decision register disposition: X01 engineering dependency direction remains unchanged; commercial offer/scope is external. X02 route, permission, durable operation identity and recovery were implemented under the explicit F0 authorization; live schema/entitlement and runtime proof remain pending. X08 F0 platform changes are authorized; specialist module-owner effects outside F0 remain unapproved. X10 repository adoption/F0 scope is authorized; sector launch approval remains external. P01-P15 remain external legal, finance, treasury, tax, accounting, payments, inventory, projects, payroll, and commercial decisions; none is fabricated or represented as approved. X03-X07 and X09 retain their documented specialist/customer evidence requirements.
- Final review and verification remain open; no source build or test has passed in this session.

## External decision packet

### X01-X10 engineering and external closure

- **X01 — Engineering resolved:** preserve the existing hard dependency graph; no silent optionalization or new entitlement. **External:** commercial offer, launch country, and the explicit paid-module grant set.
- **X02 — Engineering implementation present; verification pending:** the Platform Kernel durable command owner is implemented in F0. **Pending:** successful build, current database compatibility, signed-entitlement ingestion proof, concurrent request proof, restart/replay proof, and audited outcome inspection.
- **X03 — External specialist decision:** launch-country seller and land rights, permits, and release authority.
- **X04 — External specialist decision:** recipient/custodian/beneficiary authority and treasury restrictions.
- **X05 — External owner decision:** Payments instrument lifecycle and Banking statement reconciliation contract.
- **X06 — External specialist decision:** contract/document types, tax and e-invoice treatment, recognition, advances, retention, and corrections.
- **X07 — External owner/specialist decision:** custody, labor/equipment sources, shared/sold-cost allocation, and commission authority.
- **X08 — F0 scope authorized and implemented in source; integrated verification pending:** A1-A4 engineering corrections are in the authorized F0 scope. Sector owner adoption of the wider packs, affected-module contracts, and real-stack regression evidence remains open.
- **X09 — External customer evidence:** no anonymized representative developer workbook or pilot packet was supplied; existing contractor workbook evidence remains limited to the cited cells above.
- **X10 — F0 documentation adoption authorized and verified:** 16 original source documents match 16 checksum entries. This does not approve sector implementation or launch.

### P01-P15 external specialist decision ledger

All 15 policy rows remain **external decisions required**. None is an engineering choice and none is represented as approved.

- **P01-P04:** legal authority for seller/title/release, property and unit rights, exclusive allocations/co-buyers, signed amendments, assignment/swap/cancellation/refund, and handover/registration evidence.
- **P05-P07:** legal/finance/treasury authority for actual payer, recipient, custodian, beneficiary, restricted or assigned receipts, and approved AR/AP/GL/cash/FX/reversal vectors.
- **P08:** Payments and Banking owner approval of the real cheque/statement lifecycle, clearing, returns, replacement, and accounting evidence.
- **P09-P12:** tax/legal/accounting approval of contract and invoice types, effective-dated tax/e-invoice treatment, advances, retention, revenue recognition, and period corrections.
- **P13-P15:** Inventory, Projects, Accounting, HR/Payroll, and commercial approval of actual material custody, labor/equipment sources, land/shared/sold-cost allocation and correction, and broker commission earning/clawback.

The user has authorized the bounded F0 repository scope and the A3 command owner. Specialist approvals and customer evidence remain external; the execution sandbox still lacks Docker pipe access, host-provided Compose secrets, and the two required .NET SDK workload locator directories. No request for routine implementation choices is outstanding.

## Skill and manual receipt

Read: `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`, `.agents/skills/erp-backend-architect/SKILL.md`, `.agents/skills/erp-frontend-architect/SKILL.md`, `.agents/skills/erp-analysis-architect/SKILL.md`, and `.erp-frontend/profile.md`. Backend and frontend gates apply to the corresponding F0 fixes; no Analysis source or design change has been started.

## Current state and next action

- Last meaningful change: durable Platform Kernel module activation/go-live command service, API authorization routes, resumable contributor contract, operation progress migration, and focused lifecycle compatibility/retry tests.
- Environment: `backend/global.json` requests SDK `10.0.102` with `latestFeature`; installed `10.0.402` is the resolved compatible feature-band SDK (`dotnet --version` from `backend` returns `10.0.402`; installed SDKs are `9.0.308` and `10.0.402`). A diagnostic `dotnet build Core\Core.csproj --no-restore -v:diag` resolves the requested SDK but exits before compilation because `Microsoft.NET.SDK.WorkloadAutoImportPropsLocator` and `Microsoft.NET.Sdk.WorkloadManifestTargetsLocator` are missing from the installed SDK directory. `dotnet --info` is denied opening the Windows Service Control Manager in the restricted execution context. Docker CLI/context are installed and configured (`desktop-linux`); engine pipe access is denied from this execution context. Compose additionally needs existing host-provided `TODIR_DEV_*_PASSWORD` variables, unavailable in this process. This is evidence of sandbox/credential visibility limits, not evidence that the user's host Docker environment is stopped. Escalated execution is disabled by the approval policy, so no elevation request can be made here.
- Verification attempted: focused `EntitlementGuardTests`, compatibility/recovery tests, and diagnostic test invocations; no test result was produced. The final focused invocation stalled in this sandbox and was interrupted. Core build exits 1 before compilation on the two missing workload locator SDK directories. No test is claimed as passed. `git diff --check` completed without output on the final focused-test command.
- `git diff --check` passed for mission-touched tracked files; the earlier full-tree check emitted a CRLF warning for the pre-existing Inventory manifest change.
- The `module_instance` scope-identity migration includes a duplicate/invalid-row preflight and the DbMigrator runs it with tenant RLS temporarily relaxed in its transaction. Existing development rows still must be inspected directly before applying it; no migration has been run and no records were changed.
- A separate `NavigationSecurityAcceptanceTests.cs` working-tree change appeared after the initial inventory. It has not been modified by F0.
- Next executable work: repair the installed .NET 10.0.402 SDK workload locator files or expose a complete host SDK to this session; make the existing running development PostgreSQL service and its already-provisioned credentials reachable from the execution context; then compile, fix any source issues, add/run deterministic PostgreSQL coverage for A3 idempotency, concurrency, failure recovery, go-live and audit, run A1/A2/A4 focused tests, inspect current scope identities before migration, and execute applicable final gates. Do not start Construction or Real Estate module implementation.

## Final engineering closeout reconciliation — 2026-12-14

This supersedes the earlier pending-verification notes above for the bounded F0 closeout. It does not reopen completed source work and does not close the external X/P gates.

### Status separation

| Track | Status | Meaning |
|---|---|---|
| F0 Engineering Completion | **BLOCKED — substantial implementation, targeted runtime evidence incomplete** | Build, Core/Architecture/frontend gates, seeded navigation acceptance, restart/replay, go-live, revocation and scope precedence are proven. Direct PostgreSQL evidence for concurrent workers, lease fencing, request-hash conflict, revocation before completion, and migration safety against representative existing rows is still missing. The applicable security gate is blocked by unavailable authorized credentials. |
| Canonical Documentation Adoption | **COMPLETE for the authorized F0 staging/adoption package** | The 16-document candidate package and 16 SHA-256 entries still match; the F0 scope and engineering receipt are recorded here and in the closure register. This is not sector-pack approval. |
| Business and Specialist Policy Approval | **BLOCKED** | P01–P15 remain unresolved external legal, tax, accounting, treasury, payments, inventory, projects, payroll and commercial decisions. |
| Industry Implementation Readiness | **NOT READY** | No unrestricted Construction or Real Estate Development implementation is authorized. |
| Commercial Go-Live Readiness | **NOT READY** | Launch country/offer, specialist evidence, pilot, restore and human acceptance remain open. |

### Evidence matrix for F0-A1–A4

| Requirement | Existing evidence | Disposition |
|---|---|---|
| A1 latest signed entitlement and fail-closed projection | Core 103/103; frontend 328/328; seeded `NavigationSecurityAcceptanceTests` 29/29; revocation and unknown/missing-state denial | **PASS for executed evidence**; no new suite repeated |
| A2 legal-entity override and tenant fallback | Seeded scope-precedence and scope-conflict tests; direct API/navigation parity; migration policy validated 344 SQL files | **PASS for executed behavior**; existing-data migration safety remains unproven |
| A3 durable activation/go-live | Seeded PostgreSQL/API test proved activation, persisted `AwaitingGoLive`, host restart replay with same operation and one attempt, go-live, audit and usable warehouse | **PASS for restart/replay/go-live evidence** |
| A3 concurrent worker protection and lease fencing | Advisory-lock and `lease_epoch` fenced SQL paths reviewed in source; no dedicated PostgreSQL race/stale-worker test was executed | **NOT PROVEN** |
| A3 idempotency and request hash | Same-key replay retained one operation and one attempt; no changed-payload replay test was executed | **Replay PASS; hash-conflict NOT PROVEN** |
| A3 revocation before completion | Post-activation revocation denied a new POS activation and created no operation; no mid-flight revocation-before-completion test was executed | **Post-revocation PASS; required timing variant NOT PROVEN** |
| A4 ordinary ERP/security regression | Backend build 0 warnings/errors; Core 103/103; Architecture 23/23; frontend typecheck and architecture PASS; seeded navigation/finance acceptance PASS | **PASS for executed scope; security project blocked** |

### Security verification

The applicable gate is `backend/Tests/Security/SecurityTests.csproj`: F0 changes affect tenant/entity scope and effective-access enforcement, so this gate remains relevant. It was executed once with the documented development shape for `TODIR_P04_ADMIN_CONNECTION` and failed all 7 tests at PostgreSQL authentication with SQLSTATE `28P01` for `postgres`. The canonical Compose endpoint `127.0.0.1:15432` was also TCP-unavailable. No password reset, privilege change, RLS weakening or bypass was attempted.

Exact external action required: expose the authorized development PostgreSQL admin connection by starting the existing Compose service on `127.0.0.1:15432` with its already-provisioned `TODIR_DEV_POSTGRES_ADMIN_PASSWORD`, or provide that approved connection through the existing environment mechanism; then rerun only `dotnet test backend/Tests/Security/SecurityTests.csproj`.

### Ownership review

`backend/Tests/Modules/Inventory/InventoryPostgresIntegrationTests.cs` remains unrelated parallel work and is deliberately excluded from F0 staging/commit. The `adjustments-tab.tsx` date-rendering correction is retained as F0-A4 work: it fixes a governed localization defect discovered by the final frontend architecture gate, without changing Inventory business ownership or workflow semantics. The navigation fixture changes are F0-owned because they encode the A1 fail-closed lifecycle projection contract.

### Next executable action

After the authorized database connection is available, run only the missing targeted evidence: one PostgreSQL race/replay/hash-conflict/fencing test path, one mid-flight entitlement-revocation path, one forward migration against a representative existing snapshot with duplicate preflight inspection, and the SecurityTests project. Do not rerun the already passing suites unless one of these changes affects them. Do not start W2, Construction, or Real Estate implementation.
