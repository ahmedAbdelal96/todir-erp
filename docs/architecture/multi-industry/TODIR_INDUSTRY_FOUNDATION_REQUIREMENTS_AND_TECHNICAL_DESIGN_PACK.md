# TODIR — Industry Foundation Requirements & Technical Design Pack

**Version:** 0.9 — integrated proposed foundation baseline for final design freeze  
**Date:** 2026-12-13  
**Repository:** `ahmedAbdelal96/todir-erp`, `dev`  
**Selected source inspection:** `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10` (2026-12-13 17:59:52 UTC)  
**Phase 1:** Construction and Real Estate Development only.  
**Status:** DESIGN DRAFT; not implementation authorization, runtime acceptance, commercial pricing approval, or local compliance certification.

## 0. Mission contract and decision precedence

This pack is the shared implementation design for the two sector packs, not a third industry module. It reconciles the platform and horizontal-owner work once, establishes the conditions under which each sector may operate independently, and makes the implementation order and remaining decisions explicit. It preserves the business and UX acceptance oracles of both vertical packs. It is deliberately not a replacement for their specialized domain specifications.

The governing sources are the existing repository ADRs, canonical module packs, root/scoped AGENTS manuals and applicable Skills, then the approved final versions of the three sector/foundation packs. The current drafts inform the freeze; they do not override an accepted ADR by implication. Where this pack proposes an amendment, the accountable owner records the decision in the actual governing source before coding. Do not write a new competing manual, duplicate module pack, generic workflow engine, or separate product repository. Do not allocate a new module number without checking the existing register.

- **OBSERVED**: directly inspected source excerpt or manifest at the specified commit. The evidence register differentiates current inspection from inherited pinned evidence. Presence of code, table or test does not prove its runtime behavior.
- **PROPOSED**: selected design for freeze, subject to owner and Product Owner reconciliation. Proposed route, table, event and permission names are not existing contracts.
- **BLOCKED**: a specific missing policy, contract or evidence prevents the affected consequential effect or release. Do not invent defaults or substitute safe capture for a required completed effect.
- **DEFERRED**: explicitly out of phase 1 unless mandatory pilot evidence changes authorized scope.

Product mandate: actual work first; routine authorized entry without unnecessary approvals; direct retrospective recording of real events without fabricated upstream documents, cash, stock, or journals. A user should not need Excel to finish a supported daily task. Imports, exports and approved external evidence remain useful, but not compensation for a missing operational workflow. Simplicity is not permission to remove financial, legal, stock, concurrency or privacy controls. When a legitimate observation cannot yet produce a lawful owner effect, capture its true status and evidence, show accountable remediation and aging, and prevent false completion. No unattended backlog can be called a finished journey.

## 1. Scope, customer eligibility and non-goals

| ID | Foundation requirement | Result |
|---|---|---|
| IF01 | One product, declarative industry profiles | Construction and Real Estate Development are composable commercial offerings; one runtime, database architecture, shell and design system. |
| IF02 | Existing entitlement, lifecycle and authorization | Independent commercial grant, operational readiness, business activity, permission and resource scope; no alternate access engine. |
| IF03 | Dependency preview and resumable setup | Deterministic actual manifest closure; versioned preview, explicit confirmation, owner setup, safe retry and go-live. |
| IF04 | Mixed activity and deactivation | Shared owners activated once; authorized historical access preserved; no silent removal of live dependencies. |
| IF05 | One common financial path | Receipt, allocation, cheque, external settlement, invoice/correction, tax and ledger ownership; separate sector obligations. |
| IF06 | One project/cost/commitment and inventory truth | Site and property references map to Projects and actual source owners; no duplicate cost, stock or commitments. |
| IF07 | One permission-driven UX | Governed native routes, task entry, narrow-role discoverability, Arabic market language, no duplicate forms, safe context and freshness. |
| IF08 | Typed cross-owner orchestration | Owner transaction or durable outcome; idempotency, evidence, repair, source reconciliation and audit. |
| IF09 | Migration, historical record and operational resilience | Reconciled openings, non-destructive updates, retention, rollout and restore; no fake historical transactions. |
| IF10 | Common acceptance and implementation governance | Shared extension tested once with both sector effects and ordinary ERP regressions; every prior requirement retained. |

Target pilot: contractor with multiple sites or single project; developer with one building or many phases, outsourced or self-performing; mixed construction/developer activity in one entity; multiple legal entities in one tenant; unchanged general ERP tenant. The initial Egypt discovery hypothesis does not fix launch country, statutory rates, approved templates, pricing or sale terms. No forced subcontractor/broker user account. A marketing-only brokerage, facility/property management and leasing business, mortgage originator or advanced EPC project is not silently included in this first vertical scope.

Non-goals: industry studio, arbitrary metadata or script engine, a generic cross-sector contract aggregate, universal workflow/task DB, separate ledger/cash system, extra generic project master, automatic SaaS billing or upselling, cross-tenant settlement, native mobile app redesign, full offline posting, BIM/CAD, market portal, escrow or securitization engine unless an approved pilot requires expansion. Do not reopen unrelated core work. Existing Module 30 is tenant-business recurring commercial contracts; its pack §boundary explicitly distinguishes TODIR product SaaS billing (platform/control plane). Do not use tenant invoices or recurring contracts to sell TODIR subscriptions.

## 2. Architecture and authority

```
Commercial package (control plane) -> existing signed tenant entitlement
                      |
Entity activity profile (Platform configuration, versioned)
                      |
        registry + dependency preview + lifecycle owner
                      |
    Construction       Real Estate Development
           \              /  optional Construction integration
         horizontal owner capabilities and typed events
   Projects | Directory | Purchasing | Inventory | Expenses
   Payments | Banking | Subledger | Invoicing | FinanceBase
   Ledger | Tax | Accounting | CRM | Support | Planning | ...
                      |
     existing kernel, auth, RLS, coordinator, outbox/inbox,
        numbering, files, audit, approval, communication
```

No horizontal module hard-depends on a sector. Both may consume actual shared contracts; an optional typed Construction capability may be used by Real Estate Development when entitled and operational, not a reverse or mandatory dependency. Profiles contain no contract, stock, payment, tax or authorization logic. No global DbContext; no direct access to another owner's schema. Public shared contracts are framework-neutral; a capability's scoped availability and actual permission must be validated by its owner. No optional dependency may disappear from an already committed obligation without an explicit safe retention/closure policy.

| Concept | Authority | Scope | Does not imply |
|---|---|---|---|
| Commercial product/package | Control plane / existing product entitlement administration | tenant commercial agreement | activation, user permission, purchase confirmation |
| Signed module grant | Platform entitlement authority | tenant, version/validity | scope selection, go-live, data access |
| Profile applied | Platform industry setup | legal entity, one or both activities | entitlement, automatic role grant, activation |
| Operational readiness | existing module lifecycle | existing tenant/entity scope | permission or record access |
| Effective permissions | IAM / effective-access owner | authenticated membership, legal entity, branch | cross-entity/project visibility |
| Business record scope | module owner | project/site/unit/contract and party relationship | access to other records or money |
| User preference | existing navigation preferences | membership/context | changing security or hiding mandatory work |

One company can perform both activities. A mixed entity has the same bank, customers, users and finance masters, with separate commercial contracts and source provenance. Different legal entities may share tenant-level Directory identities but not receivable, payable, cash, project/unit record rights or ledger amounts. No automatic intercompany offset or consolidation. Profile application does not create a branch, project or warehouse automatically; only the respective owner can create a real record when necessary.

## 3. Current implementation evidence and foundation-specific gaps

At the inspected SHA the complete tree listing was not truncated. Module manifests for current owners were retrieved in two batches; neither new sector is present in the observed earlier full module listing (recheck exact registration before implementation). The existing registry knows manifest ownership, `Purchasable`, hard dependencies, optional capabilities and lifecycle. ADR-008 and ADR-009 define manifest validation and separate entitlement/activation; ADR-004 prohibits direct cross-schema ownership access. Keep these decisions.

| ID | Observed seam (current SHA) | Required closure / risk; not a demonstrated production incident |
|---|---|---|
| FG01 | `backend/Core/Modules/ModuleSystem.cs` L9–24,34–62: manifest registry validates missing dependencies/cycles; hard dependents and topological ordering. | Reuse registry. Profile manifest is declarative composition, not a second registry. Compute actual transitive closure and distinguish functional vs technical prerequisites. |
| FG02 | `backend/Core/Entitlements/Entitlements.cs` L8–35 signed snapshot model/HMAC/version; `EntitlementStore.cs` L24 loads latest. `NpgsqlModuleLifecycleEnforcer.cs` L48–65 checks existence of any unexpired snapshot containing module, without latest-version selection in that SQL. | Source-level inconsistency candidate: older still-valid grant may be considered after newer removal. Unify authoritative latest verified snapshot resolution for lifecycle, effective access and endpoint decisions. Verify real integration and ingestion signature path; do not claim exploitation. No fallback to older grant if latest revoked/invalid/expired. |
| FG03 | `ModuleSystem.cs` L139–195 async activation, dependency list, contributor calls and in-memory execution/locks; L198–244 deactivation. SQL `platform.module_instance` and `platform.module_operation` exist. | Persist owner-operation checkpoints and payload identity through existing lifecycle infrastructure; prove production wiring, restart/multi-instance and distinct-key serialization. In-memory dictionaries alone cannot prove durable provisioning. Do not add a second lifecycle service. |
| FG04 | `platform-kernel-schema.sql` L480–495 nullable scope ID, L1121–1122 ordinary UNIQUE(tenant,module,scope_type,scope_id). | PostgreSQL ordinary uniqueness permits multiple NULL values; check subsequent migrations and actual tenant scope representation. Require exactly one normalized tenant instance and one per valid entity. Review duplicates before forward-fix; no silent merges. |
| FG05 | `NpgsqlModuleLifecycleEnforcer.cs` L69–88 chooses legal-entity override then tenant. L91–137 denies absent purchasable status, invalid states and read-only mutations. `PlatformHostingExtensions.cs` L538–568 reads first 100 instances and projects statuses. | Exact scoped owner lookup, not first-page result; prove >100 rows and late override; ensure correct branch/entity and dependency resolution. Align backend projection, frontend and guards. |
| FG06 | `frontend/core/runtime/effective-access.ts` L216–270 returns true for an entitled module without known disabling state, including absent/unknown status in inspected code. Backend fails closed for unknown and absent purchasable state. | Align new and affected paths with authoritative projection; unknown/missing state must not produce actionable UI. Retain explicit core defaults only as resolved by owner. Verify narrow role, direct link and scope race. |
| FG07 | Banking hard dependencies include POS and Payroll; Payments -> Expenses -> HR; paid flags observed (§4). | Commercial/technical graph reconciliation required. No implicit license grant, activation or package price. See dependency policy. |
| FG08 | `PlatformHostingExtensions.cs` L378 modules, L467 effective-access, L658 tenant modules, L676 tenant entitlement GET routes; no write route proved in these excerpts. | Inspect actual admin mutation/provisioning/control-plane path and authorization; add minimal owner command surface if absent. Do not claim current setup wizard or real billing automation exists. |
| FG09 | Existing `NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md` §§3–32: owner-derived work, narrow Purchasing first slice; notification state not work completion. | Reuse registered owner adapters only if applicable. No sector inbox/table or unapproved universal rollout. |
| FG10 | Existing source seams and gap registers in both sector packs; current code evidence below. | Owner amendments and acceptance once; no duplicate fixes by two Agents. |

FG02–06 are targeted review and verification requirements, not instructions for indiscriminate security refactor. Inspect later migrations, actual service registration, ingestion and endpoint chain before confirming a defect. Correct source-confirmed in-scope defects through existing owner, add negative tests, rerun affected ordinary module regressions. Preserve general ERP behavior; do not introduce blanket authorization based on profile.

## 4. Dependency and packaging design

### 4.1 Three independent sets

1. **Deployment closure** = actual registered technical dependencies of selected module code; binaries and schemas may be present for all tenants in the monolith. This is not a commercial grant.
2. **Operational prerequisites** = requirements of actual authorized commands and lifecycle manifest. Until a hard edge is formally changed, treat it as required; never bypass lifecycle by calling a service directly.
3. **Customer package** = approved commercial entitlement and enabled activities; user-facing tasks appear only when entitled, operational and authorized. Optional enhancements are explicit.

Use actual registry edges, not a hardcoded shopping list or the diagrams in predecessor studies. Candidate full Construction roots from Construction Pack §3 include `projects,directory,catalog,finbase,purchasing,inventory,expenses,payments,invoicing,subledger,ledger,tax,platform-kernel`; real estate root selection follows RE Pack §§3/17, including project and financial source support. Banking and Accounting are operationally necessary for applicable real-world financial/reconciliation/statement workflows; include in full-scope validation; classify Support, CRM, Planning, Analysis, FixedAssets, Service, Payroll by actual required task rather than assuming all optional for every deployment. If a required feature depends on a missing module, profile preview lists it and refuses affected activation/go-live or required workflow; cannot market a reduced product as the full scope. An outsource-only developer uses Purchasing/Projects cost routes without Construction. A self-performing developer can link one Construction project through its public capability; cost sources are still one owner fact.

### 4.2 Actual graph at reviewed pin

All rows below are manifest observations at the current pin, not commercial package prices. All inspected manifests have tenant scope. The graph shown is the inspected subset; the actual entire registry remains authoritative.

| Module | Purchasable | Hard dependencies |
|---|---|---|
| `accounting` | Yes | platform-kernel, finbase, ledger, subledger |
| `analysis` | Yes | platform-kernel, subledger |
| `banking` | No | platform-kernel, directory, finbase, ledger, subledger, payments, pos, payroll, tax |
| `catalog` | No | platform-kernel |
| `crm` | No | platform-kernel, directory |
| `directory` | No | platform-kernel |
| `expenses` | No | platform-kernel, hr |
| `finbase` | No | platform-kernel |
| `hr` | Yes | platform-kernel |
| `inventory` | No | platform-kernel, catalog, finbase |
| `invoicing` | No | platform-kernel, directory, catalog, finbase, pricing, tax, ledger, subledger |
| `ledger` | No | platform-kernel, finbase |
| `payments` | No | platform-kernel, directory, finbase, ledger, subledger, expenses |
| `payroll` | Yes | platform-kernel, hr, ledger, payments |
| `planning` | Yes | platform-kernel |
| `platform-kernel` | No | — |
| `pos` | Yes | platform-kernel, directory, catalog, pricing, tax, inventory, payments, invoicing, ledger |
| `pricing` | No | platform-kernel |
| `projects` | Yes | platform-kernel |
| `purchasing` | No | platform-kernel, directory, catalog, finbase, pricing, tax, invoicing |
| `sales` | No | platform-kernel, directory, catalog, finbase, pricing, tax, invoicing, subledger |
| `subledger` | No | platform-kernel, ledger, directory, finbase |
| `support` | Yes | platform-kernel, directory |
| `tax` | No | platform-kernel |

Illustrative dependency computations (existing owners only; not final roots for either new module):

- **Construction baseline roots:** 15 existing modules in closure; purchasable prerequisites: hr, projects. Topological order: platform-kernel, projects, directory, catalog, finbase, pricing, tax, ledger, subledger, invoicing, purchasing, inventory, hr, expenses, payments.
- **Same plus treasury and accounting:** 19 existing modules in closure; purchasable prerequisites: accounting, hr, payroll, pos, projects. Topological order: platform-kernel, projects, directory, catalog, finbase, pricing, tax, ledger, subledger, invoicing, purchasing, inventory, hr, expenses, payments, pos, payroll, banking, accounting.
- **Outsourced developer financial roots:** 20 existing modules in closure; purchasable prerequisites: accounting, hr, payroll, pos, projects. Topological order: platform-kernel, projects, directory, catalog, finbase, pricing, tax, ledger, subledger, invoicing, purchasing, hr, expenses, payments, inventory, pos, payroll, banking, accounting, crm.

### 4.3 Selected dependency policy (requires freeze)

Preserve current manifest DAG until an accepted owner change. Do not grant POS or Payroll by implication. Investigate whether Banking's POS and Payroll edges are truly mandatory or only optional settlement/read seams; if actual code, migration, seed, integration and lifecycle tests prove they can be optional, make the smallest approved owner manifest/capability amendment, with real regression for POS and Payroll when enabled and ordinary Banking when absent. Do not remove an edge just to make a diagram prettier. Similarly inspect Expenses -> HR and Payments -> Expenses; HR may be legitimately needed for employee custody/reimbursement; do not invent fake employee records or disable controls for an external crew. If hard dependency remains, product/commercial owner must explicitly include a legitimate grant/activation in the package or reject the affected package configuration. No price decision in this pack. Module purchasability and tenant-level entitlement do not imply all legal entities must use the activity. If the kernel cannot represent the intended commercial scope today, close the kernel contract first; do not create an entity-based license engine.

## 5. Minimal industry profile design

### 5.1 Registry and data

Choose a small code-backed immutable registry, with localized translation keys and validated owner references. IDs `construction` and `real-estate-development`; the unchanged ordinary ERP is absence of a selected industry profile, not a new paid `general` module. A profile is additive, not an exclusive tenant type. A registry release is an immutable ID/version/digest; deployment retains supported historical versions or stable recorded interpretation. Manifest version differs from profile version and from entitlement version. Do not allow arbitrary SQL, code, expressions, field definitions or executable templates.

Proposed profile definition:

| Field | Meaning / invariant |
|---|---|
| `profileId`, `profileVersion`, `definitionDigest` | Stable recognized code, immutable published version and canonical hash. No arbitrary client-supplied definitions. |
| `labelKey`, `descriptionKey` | existing i18n resources; no raw technical text. |
| `sectorModuleId` | registered module for specialized commands; until registered mark unavailable, never bypass. |
| `requiredRootModuleIds` | explicit roots for approved scope; actual transitive closure from registry. |
| `optionalCapabilities` | owner capability ID and business reason; explicit availability and fallback; required workflow cannot silently lose support. |
| `setupSteps` | ordered finite owner setup identifiers, prerequisite, required/conditional marker, localized description, versioned owner command; no arbitrary calls. |
| `roleTemplateRefs` | suggestions only, existing IAM role-template mechanism if supported; no automatic grants. |
| `destinationRefs` | stable existing registry IDs, prioritization only. |
| `templateRefs` | approved editable categories/document/layout suggestions with stable provenance; not fake transactions or statutory values. |

Platform owns entity selection, profile operation and references to lifecycle/owner results, not owner configuration or business state. Prefer reuse of existing platform operation infrastructure. If no suitable record exists, minimum proposed persistence is `platform.industry_profile_selection` (one current row per tenant/entity/profile, selected version/digest, status, optimistic version, actor, timestamps) and `platform.industry_profile_apply` plus `platform.industry_profile_apply_step` (one confirmed plan and owner checkpoint per step). Actual table names, permission codes and migrations to freeze with owner. Do not add profile table to every module. Setup status is a projection of authoritative module and owner readiness; cached state is never a grant.

Logical keys and constraints for candidate tables:

| Record | Columns and integrity |
|---|---|
| selection | tenant_id, legal_entity_id, profile_id, selected_version, definition_digest, selection_state, version > 0, created/changed at/by; unique `(tenant_id,legal_entity_id,profile_id)`; tenant/entity FK inside Platform; recognized profile/version; optional removed timestamp; retained history via audit. |
| apply | tenant_id, legal_entity_id, operation_id, profile_id/version/digest, mode (Apply/Upgrade/RemoveSelection), base_selection_version, expected_entitlement_version, expected_registry_digest, request_key, payload_hash, confirmed_by, confirmed_at, state, last_failure_code, timestamps; unique scoped operation key with same hash; tenant+entity+operation ID; at most one active consequential profile plan per entity; no stored secret/payment credentials. |
| step | tenant_id, legal_entity_id, operation_id, stable step_code, ordinal, owner_module_id, owner_operation_ref, expected_owner_version, status, attempts, lease_epoch, lease_until, safe_error_ref, updated_at; unique scoped operation/step; FK to apply in same owner; no copied financial facts; terminal result references. |

Every new row RLS enabled and forced under existing tenant binding; API validates legal entity and actor membership; appropriate tenant/entity/state index for bounded queries. No FK to other business schemas. Same-owner composite FKs prevent tenant mismatch. Verify exact physical DDL and privileges, schema owner, migration order and seed registration before implementation. Use forward-fix migrations only, no destructive reset. For module_instance tenant-null identity FG04, choose a normalized non-null scope key or partial unique indexes after verifying actual existing semantics; entity override requires real entity scope. Migration detects and quarantines conflicting rows with evidence; never arbitrarily choose the most convenient record. Existing `module_operation` unique tenant/idempotency key preserved; stable namespace includes scope/operation type and payload identity. Do not replace platform audit with a new parallel audit log.

### 5.2 Setup preview, confirm and recover

Task sequence for an authorized company administrator:

1. Open existing Settings company context; inherit current entity and branch where relevant. Only offer a selector when multiple authorized entity choices are meaningful. Display current activities and readiness, not an imposed signup path.
2. Select Construction, Real Estate Development, or both. Show what each does, explicit existing/required/optional modules, unavailable prerequisites, entitlement changes needed (request through current commercial process only), existing setup to preserve, editable templates, relevant roles and estimated work in plain business terms. No automatic purchase or role grant. A missing profile registration or unavailable source is explicit.
3. Server creates deterministic preview: selection and registry versions, current latest entitlement version, resolved dependency states, owner configuration prerequisites, proposed no-op/existing/required steps, affected scope, impact/warnings. Preview has no side effect. Return plan fingerprint/expiry, not an authorization token. Do not include data from another entity. Unavailable owner lookup is unknown, not empty.
4. User confirms consequential setup once, with explicit choices. Re-evaluate current scope/permission, entitlement, owner versions and plan hash. A changed decision returns conflict and a fresh diff; never apply a stale preview. Duplicate confirm with same key/payload returns same operation and status.
5. Serialize per normalized entity/profile operation, coordinate shared tenant-scoped activation by existing owner instance identity. Activate in actual topological order with scoped entitlement and readiness; existing active instance is reused. Owner go-live, reconciliation and role decisions stay in existing owners. No profile service direct SQL to set module Active. Required steps confirmed by authoritative owner; optional skip explicit. No fake opening balances or zero postings.
6. Durable checkpoint after each owner effect. A crash before/after owner commit is reconciled by stable owner operation key and read/status capability. On retry, resume only unfinished/reconciled steps; never repeat a confirmed financial or master effect. Two simultaneous profile requests share prerequisites. A stale worker cannot commit after lease changes. Never treat timeout as failure permitting a new duplicate command.
7. Display Ready only after required setup and applicable lifecycle state are verified. If pending finance/go-live, provide specific next task/owner link. If partial, show completed, failed, waiting and retryable steps with permission-aware recovery; no mandatory support ticket for solvable routine issues. Owner permission changes during execution stop new actions, preserve existing facts; resume by a currently authorized actor with audit. Distinguish profile selection, progress, module status and actual business availability.
8. Update navigation defaults for eligible tasks only. Never remove previously authorized destinations; no menu duplication for shared Payments, Projects or Banking. Existing users with no selected profile retain same experience.

State proposal: NotSelected -> Selected -> Applying -> Ready or NeedsAttention / AwaitingOwnerGoLive -> Applying; RemovingSelection -> Removed. A selection can remain selected with dependencies blocked; UI clearly shows needs attention. Apply operation: Prepared/Confirmed/Running/WaitingOwner/Unknown/FailedRetryable/FailedPermanent/Succeeded/CancelledBeforeEffect. Cancellation after any committed owner effect cannot roll back the world; preserve outcomes and use owner-specific safe correction or removal preview. Plan expiry does not undo confirmed effects. Recovery must check current permission and active entitlement; never resurrect revoked access from old plan. Do not conflate profile readiness with financial posting readiness or automatically mark a developer project ready to sell units.

### 5.3 Upgrade and remove

Upgrade preview is a three-way diff (old template reference, current owner data, new template): preserve user edits, never overwrite approved configuration or signed contract, new suggested rows require explicit review, stable semantic keys ensure no duplicate category/template. A failed upgrade leaves the previous effective configuration intact where possible and explicit partial outcome for committed owner changes. Downgrade is not destructive rollback of business data. Removing an activity only removes profile prioritization by default; module/license deactivation is a separately confirmed existing lifecycle command with impact analysis (shared active profile, active dependents, open obligations, data retention, pending owner effects). No auto-cancel of both profiles because a shared module is removed. Hard dependencies and mandatory continuing obligations block unsafe removal. A company must still be able to perform approved financial follow-through under an explicitly adopted lifecycle/entitlement policy; current ReadOnly/WindDown guards forbid ordinary mutations, so do not invent a broad mutation exception. Maintain necessary entitlement and active owner while open obligations are resolved, or obtain an approved narrowly defined wind-down/archival path in the existing lifecycle owner. Until policy is resolved, refuse consequential deactivation. No historic access promise when entitlement explicitly revoked contrary to current commercial policy: determine permitted read-only archival contract with Platform/Product/legal, not a client bypass.

## 6. Platform API, access and recovery contracts

Proposed endpoints under existing versioned platform Settings/admin convention; exact prefix and permission IDs must be reconciled with actual hosting and registry, not assumed existing:

| Command / read | Request / result | Authorization and consistency |
|---|---|---|
| List definitions and selections | authorized current entity; available labels, profile version, availability, selection/readiness and owner status | profile setup/read permission; safe subset for normal users if needed; no tenant ID supplied by browser |
| Preview apply/upgrade/remove | profile IDs/versions, permitted optional choices; return plan fingerprint, missing dependencies, setup diff, impact and errors | authorized entity, read owner refs; no writes, no license pricing inferred |
| Confirm plan | plan fingerprint, expected version, stable request key, explicit confirmation; returns operation ref and outcome | server revalidates actor, entity, entitlement, graph, owner policies; payload-bound idempotency |
| Get operation | operation ref; scoped state, owner step states, next permissible action, safe error | same scope plus owner read permissions; no sensitive cross-owner detail |
| Resume operation | ref, expected version, stable retry key; returns current or new outcome | valid current actor/permissions, recheck stale and unknown outcomes before new effect |
| Deactivation impact | existing lifecycle owner | scope + role, actual hard dependents/open obligations, no profile-only removal of module |

No custom `tenantId` parameter/header from browser. Session authority is existing authenticated server binding. Resource IDs not authorization; verify legal entity and role scope on each lookup/command. Profile-admin permission does not grant owner mutation. If delegated system setup performs an explicitly approved narrow service action, owner contract and actor/correlation are recorded; no universal superuser role. Never use profile as a permission or filter to bypass RLS.

Request canonical hash includes command kind, target profile/version, legal entity, plan fingerprint, chosen semantic options; excludes volatile transport retry metadata. Same key different intent returns conflict. A new key for same already applied semantic profile/version resolves no-op or owner conflict; concurrency guard on business identity, not idempotency alone. Stable child key derived from operation + owner step + semantic target, not amount or timestamp. Retry statuses differentiate committed, pending, rejected, uncertain, stale and unauthorized. API error envelope uses existing conventions and localized business mapping (do not return raw SQL/enum). Version/permission invalidation after committed profile, entitlement or role change follows actual current effective-access contract. Existing events/outbox only if they serve owner state change; no speculative event bus.

Entitlement correctness: one latest verified signed tenant snapshot (signature, key trust, tenant identity, expiry and monotonic version); reject conflicting equal-version payload; newest validly installed snapshot supersedes older versions. If newest untrusted/expired/unavailable, fail closed, no reversion to older grant. Distinguish unavailable from legitimately unentitled in authorized admin diagnostics. Verify current ingress and storage path, not just HMAC class. Canonicalize module IDs at existing registry boundary. Effective access projection must resolve exact scoped instance for every relevant manifest without truncation and share the same rules as endpoint enforcement. Unknown or absent purchasable state denies action, core defaults explicitly resolved server-side. Explicit lifecycle owner decides read-only historical contract; no UI granting via missing status or wildcard role alone. Revocation invalidates stale projection and in-flight actions server-side; actual effect uses fresh authority. Tests cover older snapshot containing grant with newer snapshot removing it, equal-version conflict, expired, wrong tenant, unknown module, role/branch change, >100 module instances, absent status, unauthorized scope. No claims that these bugs occur in production until real evidence.

## 7. Shared owner extension register — one implementation per capability

IDs below are canonical foundation work queue candidates. They map the two drafts without overriding their specialized requirements. Reopen exact owner canonical packs, actual DTOs/contracts/SQL and current tests before coding. Shared extension is implemented and verified at owner; both verticals integrate same approved capability. A baseline working path is reused without gratuitous rewrite.

| ID | Single owner and change | Construction application | Development application |
|---|---|---|---|
| SF01 | Projects + Directory/Catalog owner context: valid project/task/cost category, scoped references, source line IDs | site, work package, expense and procurement | project/phase cost mapping; no property-as-stock |
| SF02 | Expenses/Payments/Subledger: direct authorized spend, real custody, advance issue/return/application and actual AP settlement | site worker cash, pay vendor once | development site petty cash and outsourced spend |
| SF03 | Payments/Subledger: one receipt, multi-item application, stable completion/retry and attribution | client/site funding, outstanding invoice payment | reservation deposit, split installments and multiple contracts |
| SF04 | Payments instrument owner + Banking evidence/reconciliation | incoming client and outgoing vendor cheque | post-dated schedules, batch receipt, bounce/replacement |
| SF05 | Financial owners: external payer/recipient, noncash offset/custody/AP and assigned rights | owner-direct principal offset vs owner's own obligation | broker-held, payer on behalf, restricted/assigned claims, lawful assignment |
| SF06 | Inventory/Purchasing: owned material, non-owned custody and actual commercial procurement | store transfers, owner-provided materials, certified services | developer material costs, outsourced procurement; no fake stock units |
| SF07 | Invoicing/FinBase/Tax/Ledger/Subledger: trusted sources, corrections, source mapping, approved schedule and deduction semantics | Projects receivable + Purchasing payable certificate path | distinct property source and contractual schedule issuance |
| SF08 | Projects/Accounting: actual cost, commitment actualization, class/period/correction | fee/managed spend vs cost, EAC, revenue/WIP | actual costs + sector allocation, WIP/finished/cost of sale |
| SF09 | HR/Payroll/FixedAssets/Service/Projects: actual labor/equipment facts | crew/equipment hours and source cost | only where self-performing; no forced payroll workflow |
| SF10 | Banking/Planning/Analysis/owner read models: cash position, due, forecast and reconciliation | obligations and site liquidity | installments vs issued AR, assigned/restricted proceeds and project forecast |
| SF11 | Platform files/approval/numbering/communication/My Work; Support/Service owner context | actual evidence, narrow approval only when configured, defects | handover documents, warranty cases, no external broker login |
| SF12 | Existing API/cache/import/runtime infrastructure, ownership, audit/seed/security | import site jobs, opening custody/commitments | import units/contracts/installments/payments/rights |
| SF13 | Commercial/financial owner policy validation: country/FX/tax/recognition, approved posting evidence | retention, recovery, principal-agent | deposits, contract modifications, commission, unit allocation |
| SF14 | Existing UX primitives, navigation/access, i18n and acceptance | efficient site/office daily tasks | unit/contract/collection daily tasks |

### 7.1 SF01 and SF08 — Projects as one source-cost owner

Use existing typed `IProjectSourceIntegrationCapabilities`, cost ingress/read and commitments. Preserve project and scope, source module/type/ID/line/version, effective and posting date, amount/currency and base/FX evidence. Owner facts are immutable or reversed/reclassified through approved corrections; no second sector ledger or direct SQL. Direct/indirect, attributable/nonattributable, company/third-party spend, forecast vs actual and source completeness are distinct. Property allocation is a sector-specific derived distribution of eligible facts, never another cost fact. Construction records commercial measurement and fee basis independently of Projects cost. Land/property right and construction site are not automatically WBS tasks or FixedAssets. For mixed legal entity, link same actual source fact once; source attribution can split eligible amounts with conservation, never count whole cost in both reports as two costs.

Projects actualization evidence: RE05 pinned `ProjectsRepository.cs` L297–341 has fact-key lookup and supplier invoice actualization of open commitment; inspect idempotency payload validation and actual scope. Same source cost cannot reappear on cash settlement. Open commitment = approved amount less actualized and cancelled scope; EAC = actual + remaining committed + additional not already included ETC; distinguish inclusive ETC. Supplier prepayment is not cost by itself. Actual finance classification and timing approved separately, including capitalizable development, land, borrowing, overhead, agency, inventory, impairments, cost of sale and contract WIP. Projects operational facts must reconcile to ledger classification, not replace it. Missing source amount remains unknown, not zero. Project closure is distinct from contract, unit sale, customer collection and warranty closure. Owner-dependent source effects remain available only under approved lifecycle policy.

### 7.2 SF02 — actual expenses and employee custody

Preserve existing Expenses owner, payment and advance types, custody attribution and settlement. Root Construction G02/G03 identifies mandatory submit approval and narrow advance-to-expense application seams in earlier source. Revalidate actual policy paths and extend only where confirmed. Authorized routine expense without configured required approval follows owner policy directly, not fake approval by same user. If policy requires approval, no bypass; show pending reason and decision owner. Cash in custody is not expense, direct settlement of an existing payable is not new expense, external owner's own payment is not company cash. Stable issue identity is per actual installment, not `advanceId + amount`; two equal legitimate issues are distinct. Reconcile issue, expenses, vendor settlement, returned cash and outstanding balance, with real Payments/Ledger/Subledger results; never invent employee for independent subcontractor. If only observation is possible, mark unresolved actual recipient/payment evidence and assign remediation; no fake liability or bank movement. See SF05 for nonordinary settlement, G-F1 closure.

### 7.3 SF03 — Payments, allocations and settlement recovery

Existing `PaymentsService.cs` L456–490 at prior RE05 pin: completed customer/supplier payment/advance, 1–50 application lines, target party/direction/currency, payment lock and Subledger command. Same-party, polarity, control, scope and FX guards are invariant. Subledger can handle supported cross-currency semantic applications through its approved FinBase snapshots; Payments current facade is same currency. Do not loosen to permit transfers between parties. One cash receipt can be allocated to several same-customer eligible issued open items; future contractual obligations remain sector plan, not fabricated AR. Suggest oldest eligible due first only if configured business policy and valid target; user may override within permissions, owner recalculates authoritative balance. Excess cash becomes appropriate customer credit/advance per approved policy. Multi-contract context comes from verified source mapping, not independent finance table. Batch limit 50 remains until an approved owner enhancement; for >50 use controlled owner-coordinated batches with conservation, stable child keys and explicit partial results, not hidden repeated browser submissions.

Current UI evidence (RE04/05): `receive-payment-dialog.tsx` creates then completes; `apply-payment-dialog.tsx` selects one target. Extend existing owner dialog/workbench to multi-select and preview, not duplicate real estate or construction forms. Provide one contextual command or durable owner sequence with result references: payment recorded, completion, applied, unapplied, pending/unknown; retry resumes original operation after lost response. Atomic only when actual shared transaction supports all owners; otherwise each committed fact visible and retryable. Never call create again after uncertain outcome. Preserve actual cash even if application fails; do not tell user receipt failed if it exists. Same business date from trusted company context; inspect UTC default date risk. Backend decimal and currency rounding, no frontend authoritative `toFixed(2)` financial posting. Correct finalized payment/application through owner reversal/refund with reason and original references, not edit/delete.

### 7.4 SF04 — one instrument lifecycle

Proposed Payments-owned instrument aggregate (or approved existing extension); Banking owns statement/evidence/reconciliation, Subledger owns open items/application, Ledger owns posting. Prior RE03/05 inspected `ListChequeInTransitAsync` reads `method='Cheque'` Draft/Pending; that is not full instrument lifecycle. Freeze actual table/API and bank/accounting vectors, not a separate sector cheque register. Incoming and outgoing direction, drawer/payer/payee, bank/account masked reference, cheque number and scoped duplicate identity, received/issued date, maturity date, presentation date, clearance/value date, custody holder, status history, link to obligation(s), replacement lineage, bank evidence and actual money movement refs. Unique identity must reflect verified legal instrument semantics, not assume all banks/issuers have globally unique cheque number. Physical receipt/issue, custody, deposit, cleared, returned, replaced, cancelled/returned to drawer are distinct; partial clearing if bank/legal policy supports, otherwise reject unsupported effect with evidence. Changes after clearance require reversal/correction, not edit original.

One cheque can cover several contractual installments; planned allocation/coverage not cash. Multiple cheques can cover one installment within remaining amount; duplicate promise coverage prevents accidental collection demand but does not silently close AR. Actual clearance creates/links exactly one approved payment or accounting settlement; match real bank line, handle duplicates, fees and reversal. Accounting may recognize instrument receivable/payable before cash according to approved policy; never label that as freely available bank cash. Bounce restores only previously applied effects as approved, preserves source history, fees separate, no duplicate AR if no settlement occurred. Replacement links old instrument, retains evidence and does not double current coverage. Bulk entry supports row errors and successful rows; stable row keys and replay, actual committed status visible. No promise of collecting a cheque on maturity alone. Required outgoing and incoming cases tested in both industries, one source implementation.

### 7.5 SF05 — nonordinary financial settlement and custody

Common dedicated semantic owner capability, **not** generic arbitrary party offset and not weakened ordinary apply. Ingress: actual legal entity, source obligation/line/version, payer/recipient and beneficiary with verified roles, authority/evidence, purpose, original and settlement currency/FX snapshot, amount/date, expected outstanding and original links, policy version, stable key. Owner validates authority and maximum permissible amount; financial effects from approved semantic facts, not UI journal lines. Classification examples:

| Scenario | Truth / forbidden shortcut |
|---|---|
| Customer's relative transfers funds to developer bank | actual company receipt with payer evidence and lawful attribution; never create fake second customer receipt or change debtor identity automatically. |
| Owner pays contractor's supplier directly against contractor receivable | actual external settlement, may offset rights only if lawful and approved; zero company cash movement; AP/AR and clearing effects reconciled. |
| Owner pays its own supplier for managed spend | informational managed spend for fee basis if contract allows; not contractor AP/cost/cash automatically. |
| Employee custody used to pay already issued AP | reduce custody and settle AP through owner path; no second cost. |
| Broker receives deposit for developer | custody/recipient obligation per legal authority; no developer-bank balance until actual remittance/approved settlement. |
| Assigned receivable collection by lender | identify right holder, actual recipient, restrictions/remittance; do not count as unrestricted developer cash or double cash forecast. |
| Contract assignment/refund to different party | legal authority, approved transfer/reclassification and refund eligibility; no manual party mismatch override. |

All examples require selected local legal/accounting policy and source documents before actual financial effect. Capture observation is allowed only truthfully and with visible unresolved status; actual regulated effect blocked until owner approval. Approval of policy is not mandatory per-record approval for routine authorized work. Validate reversals after partial settlement and downstream allocation, cap, recipient scope, zero cash for noncash, FX, audit and corrected source references. No broad netting between companies even if tenant identical. One financial owner implementation for equivalent semantics; distinct sector legal evidence and source contracts. RE-F3 and Construction G-F1 remain open; this document selects boundary, not a journal prescription.

### 7.6 SF06 — purchase, stock and custody

Purchasing owns PO/subcontract obligation and supplier invoice source. Construction owns measurement/certification; vendor certified work effect goes through genuine Purchasing approved partial payable path (no phantom receipt); developer outsourced work uses same ordinary procurement/project integration, not mandatory Construction. Stock receipt/issue/transfer/return/valuation remain Inventory. Project/site context inherited; warehouse required only for actual stock operation. Non-owned material needs explicit custody/ownership model and approved quantity/value semantics; no fake company owned quantity or value, no negative-stock override used to bypass ownership. Owner-provided material, direct owner consumption, chargeback and return require signed policy and actual evidence. Property unit is a unique commercial/legal object, never Catalog variant reservation or warehouse issue. Construction certificates cannot be used to release a property right. Preserve actual vendor invoice reference; never generate a random reference posing as real supplier document. Apply value corrections and actualization once; purchase invoice payment does not generate a second cost. See G-F5/G-F6 for owned vs non-owned and equipment scope.

### 7.7 SF07 and SF13 — source issuance and finance policy

Invoicing remains single legal invoice/correction owner. Existing mapper source whitelist (current recheck in RE pack: direct/sales/purchasing/pos/projects/service; property not present) and SQL source constraints in RE05; actual finalization integrates Ledger and Subledger in one transaction. Selected paths to preserve:

| Commercial obligation | Candidate trusted source | Owner boundary |
|---|---|---|
| Construction customer certificate | `projects` receivable with typed contract/customer/certificate extension | one certificate eligible charge identity; no duplicate Sales/direct invoice |
| Construction supplier certificate | `purchasing` payable, typed certified-work acceptance/partial PO | genuine service acceptance; no fake inventory receipt |
| Real estate sale obligation | new approved `real-estate-development` receivable source | contract/schedule due issuance identity; no masquerade as Projects or direct |
| Ordinary vendor invoice for developer | existing Purchasing route | actual obligation, source and project cost |
| Ordinary Sales and direct invoice | unchanged owner path | no new sector dependency in normal flow |

Map unique owner document/line/revision/purpose/issuance occurrence, amount/currency, party/address and legal entity, evidence and policy version. Explicit source provenance, payload-bound key, owner reads/authorization, actual whitelists and SQL forward-fix, manifest messaging, OpenAPI and correction path. Do not map `direct` to bypass source authority; source-module strings not proof of authorization. Finalize through owner API, return immutable invoice/journal/open-item IDs; reverse/credit/debit through owner with original provenance. A legal document can have a due schedule distinct from contractual plan; do not turn all future property installments into AR absent legal unconditional right and approved recognition policy. Do not issue legal invoice simply because user recorded a booking or certificate. Construction retention, advance recovery and deductions not equivalent to property deposit, maintenance or installment. Shared money, tax, schedule, FX and correction capabilities; distinct legal/financial vectors. No hardcoded local rates or account IDs, no revenue automatically upon invoice, cash, progress or handover. Tax/Invoicing/Ledger/Accounting owners and qualified local specialists freeze exact semantic facts and financial outcomes, including partial correction and tax transition. Prior research public source references are inherited only; no fresh legal research in this synthesis. No claim of legal validity based on prior competitor practices.

### 7.8 SF09–SF12 — reports, actual sources, evidence and migration

HR/Payroll/FixedAssets/Service supply approved actual labor/equipment/depreciation source facts once; operation logs and estimates not automatically cost. Outsource-only developer need not enter payroll or equipment records. Banking cash forecast ingests eligible owner source lines with stable source identity, due date, scenario and currency; no duplicate contractual and issued AR amounts, no cheque coverage double-count, restricted and third-party rights separate. Planning owns budgets/scenarios and actual refresh; Projects owns actual/commitments; Analysis consumes documented bounded owner reads; no invented business truth from scores or charts. Each report names scope, as-of date, currency, source/coverage, actual vs forecast and drill-through; unavailable is not zero. Do not combine group consolidated and project metrics without scope disclosure. Use current governed Analysis skill when decision support is in authorized scope.

Platform file evidence verifies owner/resource reference, permission, upload completion and privacy; signed documents and PII never embedded in open links/notifications. Use existing number sequences, audit, communication and optional policy approvals. Platform Approval decides request/decision/delegation; business owner remains state authority. My Work only via existing owner-derived adapter and scoped command. No generic task row or forced approvals; notification acknowledged != business complete. External broker/subcontractor can be recorded as Directory party without platform user; if external portal later authorized, real identity and narrow record scope mandatory, no shared login or fake employee. Support owns actual complaints and Service/Quality repair work; typed unit/contract/site references and access revocation on transfer. Preserve separate business state from support case.

Migration: entity and owner scope fixed at import, stable file batch/row identities and source references, stage -> preview -> validate -> reconcile -> confirm -> owner commit -> result; no blanket overwrite. Import masters, activities/config and historical records separately from opening financial effects. Reconcile live posted AR/AP/control balances and custody/cheque positions, cost sources, open commitments, rights and contract history as of cutover. Historical payments imported for evidence do not create new bank receipt; opening amounts through existing owner opening path, no fake old invoice or journals. Batch results show accepted, rejected, ambiguous, skipped duplicate, pending; explicit row correction/retry. Protect PII, scan evidence, permitted exports and filtered scope. Mixed entity does not multiply opening project or finance facts because two profiles are selected. Production migrations only under approved deployment/restore plan; no destructive reset, no direct copy from local research workbooks as live customer data.

## 8. Cross-owner contract and failure protocol

All shared owner extensions use existing framework-neutral shared/public contract locations and owning module DTOs. The exact physical names must be frozen with current owner pack/API and code; no assumed endpoint from the research file. Avoid a generic command DTO containing unvalidated arbitrary JSON and universal executor. Each contract is typed to actual business purpose; shared envelope is conventions, not a new financial model.

| Contract element | Required semantics |
|---|---|
| Scope | tenant from authenticated server context, legal entity and branch when actual business scope requires, trusted actor/membership, resource permission; never accept browser tenant identity |
| Source identity | source owner/module/type/document/line/revision/purpose/occurrence, original correction lineage; validate via trusted source contract |
| Time | actual event, business/effective, posting, maturity/value dates separately as applicable; legal-entity business date and closed period handling |
| Amount | original currency, precise decimal strings/DTO conventions, approved FinBase FX and rounding context, base amount only as authoritative calculation |
| Policy/evidence | actual immutable approved policy/configuration snapshots, verified file references and lawful role/authority, minimal confidential metadata |
| Concurrency | current expected version, semantic uniqueness/locks at contested aggregate, ordered multi-row locks and deterministic conflict outcome |
| Idempotency | stable original request key and normalized payload hash; same intent same outcome, changed payload conflict; same semantic fact with a new key cannot duplicate |
| Result | owner refs and versions, committed effects, pending/unknown/failed effect details, retry/compensation eligibility, correlation and safe business explanation |

For a command spanning owners, first identify whether actual transactional capabilities share the approved coordinator and transaction context. If yes, test rollback and commit of all effects together. If not, persist source intent and semantic outbox event in the same owner transaction, use existing inbox deduplication and stable child identity, receive authoritative effect confirmation, query owner status after uncertainty and reconcile. Do not declare two transactions atomic. No frontend saga. A generic durable orchestration framework is not part of scope; use each source owner's existing bounded operation and platform facilities. Source never derives financial completion from message dispatch or HTTP 202. Worker lease/retry uses fencing and bounded backoff; permanent failure remains visible with accountable task, not infinite retries. Compensation is a lawful owner correction of a committed effect, not deleting an audit record. Reconciliation checks source-to-owner and owner-to-source for missing/duplicate refs, amounts and versions, including corrections. Report incomplete coverage; never auto-repair by posting balancing fiction. Use approved audit and observability; redact sensitive identity/contract/cheque data.

Proposed event purposes for freeze (not current topic names): profile selection changed and setup outcome confirmed in Platform; existing entitlement and lifecycle revision events or read invalidation; owner receipt completed/reversed, instrument state changed, application confirmed/reversed, invoice finalized/corrected, project source actualized/reversed, verified handover/support reference. Prefer existing events and version-compatible extensions. No reverse hard dependency to sectors; source-specific adapter reads owner through public contract. Define exactly one publisher, consumer, version, dedupe key and failure resolution per actual introduced event in final owner amendment. Read-only projections must carry source version and coverage; no event projection becomes an alternate write authority.

## 9. Operational UX and Agent contract

Use the current TODIR shell and governed corporate design system, not a sector-branded alternate application. Existing root `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`, `.agents/skills/erp-backend-architect/SKILL.md`, `.agents/skills/erp-frontend-architect/SKILL.md`, `.erp-frontend/profile.md` and applicable references control implementation. Load `.agents/skills/erp-analysis-architect/SKILL.md` and its actual required documents for affected Analysis tasks. The RE04 research contains source-pinned UX evidence and Pre-Code cards; preserve them. Re-read actual current files at execution, record what was opened and apply latest applicable verification commands. This synthesis is not an assertion of skill activation for implementation or of reading all current files in full.

### 9.1 Common task surfaces

| Task | Actor, entry and minimum meaningful input | Archetype and result |
|---|---|---|
| FUX01 Select activities | company admin in existing Settings; profile choice only; entity inherited | List/setting entry -> focused setup wizard; actual preview, confirm and readiness status |
| FUX02 Resolve setup prerequisite | authorized setup/finance admin; only missing owner decision | owner existing configuration route; return to same pending step; no repeated all-fields wizard |
| FUX03 Resume/upgrade | authorized admin; select existing operation or version, inspect diff, confirm consequential change | record inspector and dedicated detail for complex plan; committed vs missing steps, exact retry outcome |
| FUX04 Receive payment | contextual customer/contract/site, amount, method and necessary real account/date override | existing Payments focused dialog with optional multi-application preview; one receipt and authoritative result |
| FUX05 Apply balance | authorized collector/accountant, eligible targets and amount overrides | existing owner multi-row workbench; before/after open items, unapplied balance, no future-AR fiction |
| FUX06 Cheque intake/reconcile | collector/treasury; actual instrument/dates/custody and evidence, optional plan coverage | quick entry or dedicated batch grid; Banking reconciliation owner path; status not assumed paid |
| FUX07 Record direct spend | site/office user, actual purpose/amount/party/source evidence; known project inherited | owner Expenses/Purchasing/Payments contextual action; correct owner path based on actual business type, no duplicate entry |
| FUX08 Record external settlement | authorized finance user, actual payer/recipient, obligation, amount and evidence | focused owner preview, approved effect or truthful pending observation, no fabricated cash |
| FUX09 Review project cost | project manager/accountant; existing project/date/scope filters | Projects workspace and owner drill-through; sector views reconcile source, no separate generic project editor |
| FUX10 Correct posted effect | authorized owner, original document and reason; preview dependent effect | focused correction dialog or dedicated workbench; immutable history, original and new references |
| FUX11 Open work or history | any narrow authorized role; current scope | existing destination registry and owner inspector/record route; no forced dashboard, read-only states explicit |
| FUX12 Opening import | migration/finance operator; scope, actual file, mapping/confirm choices | isolated import workbench; row errors, reconciliation, resume and result; no edit form in register |

One existing permission-driven navigation/destination registry is authoritative for paths, task IDs, labels, modes and permission conditions. Shared task surfaces are discoverable from contextual actions/deep links rather than reimplemented under each sector. Proposed settings destination `industry-setup` must be registered in existing settings surface (actual path to freeze). Sector task destinations remain as specified in their packs. Parent menu visible if any authorized task; user can operate with a narrow permission without unrelated module read. Favorites, recents, command palette, quick actions, sidebar and direct routes share same access projection. Contextual tabs inside one record allowed, independent task requires canonical route. User preferences can prioritize, never make access decisions. Hide unauthorized actions; explicit permitted read-only history with banner. Backend remains authorization boundary for every write and read including export and file.

Strict zero mixed view/form collision. Use `ListPage`, `RecordPage`, `DocumentPage`, shared `Dialog`, inspector drawer, `DataGrid`, `ComboBox`, typed money/date fields, existing formatters and contextual help. 1–4 fields quick dialog; 5–12 focused dialog or dedicated route; complex/multi-line dedicated entry with draft safety. Inspect rows without losing filters/page/scroll; complex record canonical route. No bespoke tables/buttons/card wrappers or second design token system. Follow governed high-contrast Oxford Navy `#102a43`, slate canvas `#f0f4f8`, white cards and crisp borders through existing tokens, not hardcoded per sector. Compact metrics, primary task and data surface visible; no gratuitous dashboards or required wizard for normal entry. Server-side pagination, bounded search and sorting; keyboard/numpad grid and accessibility; meaningful mobile tasks without promising full native offline. Search references with authorized searchable ComboBox and quick-create only when legitimate master owner permits; no free-text ID entry. Unit/warehouse/project scope cannot be quick-created to hide missing legal/stock rights.

### 9.2 Discovery Gate / Pre-Code Card template (mandatory for each affected journey)

Record once in the actual mission checkpoint, not another handbook:

- Journey/requirement IDs, actor, real job and operating conditions, owner pack section and actual source/endpoint/DTO/manifest/permission, current code and applicable skills opened.
- Inherited (I), required user input (R), derived output (D), conditional override (C), removed (X); business reason, validation, source and correction of every visible field. Know Once, Ask Never. Company, known customer, project, unit and date inherited when trustworthy; single choice read-only summary. No raw IDs, enums, config versions, account code decisions for ordinary staff.
- Single primary action, exact committed outcome and correction path; legitimate policy approval only, posted record immutable; no required prior fake documents.
- Loading, guided empty, actionable error, no permission, partial/filtered data, stale/concurrency collision; also distinguish actual pending/unknown, rejected, disabled, suppressed, unavailable and no-data. Do not translate technical errors literally. Arabic market vocabulary review (e.g. `جدية الحجز` != `دفعة مقدمة` in every policy; `شيك قيد التحصيل` != `تم التحصيل`), Arabic RTL and English LTR parity, bidi-safe numbers and currency from owner, accessible focus/keyboard and messages.
- Data volume, shared components, authoritative calculation owner, query-key dimensions, mutation invalidations, cross-user freshness, scope transition and draft recovery, exact API/backend dependency.
- Seed, automated and real-stack scenarios, negative scope, retry/concurrency/correction, actual owner result and inspected responsive screenshot/equivalent after last change.

Example FUX04: inherited legal entity/customer from authorized contract (I); input amount, method, actual account if meaningful (R); proposed eligible allocation and remaining balance (D, server); actual different date/third-party payer evidence only if relevant (C); remove duplicate project/unit/customer selectors, internal IDs and financial posting accounts (X). Payment completion and application results distinct. For uncertain network response retain submitted operation ref and query original status; if not applied, show actual committed receipt and pending application, not new receipt form. Accept only after owner rows and statement/ledger/cash reconcile, no cross-party leakage and retry exactly once. If owner capability missing, document exact dependency and fix in authorized combined mission; frontend-only work does not fabricate backend or change unauthorized scope.

### 9.3 Freshness and user safety

Use existing TanStack Query and scope/cache contract, never browser Redis or browser state as authority. For profiles, entitlement, exclusive availability, settlements and financial preview choose PostgreSQL/API-only authoritative reads for consequential decisions, with bounded owner query and fresh validation at commit; no Redis requirement. Read cache for permitted nonauthoritative lists only if measured benefit and documented owner version/invalidation. `staleTime` alone is not refresh. After mutation invalidate owning resource, linked statement and actual affected projections; cross-user changes use documented backend revision/focus refresh, not arbitrary aggressive polling. Tenant-level master query keys not artificially split by entity; scoped financial/record data include actual relevant dimensions. On organization/entity/branch/permission switch abort stale in-flight requests and invalidate access/data; no previous-scope flash. Draft recovery through existing governed adapter, session-scoped and no sensitive PII/secrets stored without approved security review. Local draft is not committed record. Offline view may show explicitly stale permitted data; no authoritative offline reservation, financial posting or activation. Reconnection revalidates versions/entitlement and reconciles original command; never automatically submit an ambiguous duplicate. Session polling does not keep auth alive. Apply seven blocking gates: Product Simplicity, Context Inheritance, Field Necessity, Workflow Efficiency, Market Language, Localization Semantics, Real Product/UX Acceptance. Passing build does not waive any gate.

## 10. Representative golden fixtures and acceptance

The following are deterministic test inputs, not actual customer data or approved journals. Financial/stock regulated effects require frozen owner vectors. Test source rows and effects, not just returned totals. No new duplicate financial fixture set replacing vertical oracles.

| ID | Input and expected invariant |
|---|---|
| IFX01 | Current graph closure roots Payments -> Expenses -> HR. Adding Banking introduces POS and Payroll. Preview reports these prerequisites and missing grants; neither profile activates them silently. Both sectors selected uses set union, not sum. |
| IFX02 | Tenant entitlement v10 contains Projects; newer v11 removes Projects while v10 not expired. No new Projects mutation using v10; exact historical read outcome per adopted policy. |
| IFX03 | Two profile setup requests share one Projects activation, same tenant; one owner instance/provisioning effect; retry after process restart same result. Legal entity override A disabled and B active must not bleed across context. |
| IFX04 | Customer contract 1,200,000: down 240,000 incl 20,000 reservation, 12 x 80,000; 50,000 collected against issued first installment. Collected 290,000; open first 30,000; future 880,000; sum 1,200,000. Future not automatically issued AR. |
| IFX05 | Same customer open items 30,000 + 80,000; actual confirmed receipt 100,000, allocations 30,000 + 70,000; remaining 10,000, no extra cash or credit. Same request replay identical. Payment 120,000 leaves 10,000 credit only if owner policy approves. |
| IFX06 | Cheque 100,000 received to cover two installments; 0 cleared cash initially; after confirmed clearance actual owner effect once; bounce/replacement retains original history and no duplicated coverage or AR. Exact accounting state from signed vector, not inferred. |
| IFX07 | Construction site custody 20,000 issued; legitimate expense 7,000; payment existing AP 9,000; return 2,000; custody remaining 2,000, company net cash out 18,000, new expense not 16,000. |
| IFX08 | Owner directly pays 245,000 against contractor obligation under approved lawful settlement: company cash 0; reconcile specific AP/AR/clearing. If owner-own obligation, no company AP or cost inferred. |
| IFX09 | Construction contract 300,000 advance 60,000; eligible 20% recovery and 5% retention; cumulative cert 100/250/300k -> current 100/150/50k; net 75/112.5/37.5k; total net225k + advance60k + retention release15k = 300k before other approved adjustments. Never apply these percentages as defaults. |
| IFX10 | Property shared cost 900,000, units 100m² and 200m², approved area driver -> 300,000/600,000, direct 50,000/80,000 -> total 1,030,000. Actual source cost conserved, no separate duplicate Project fact. |
| IFX11 | Project actual 100, committed remaining120, additional ETC50 -> EAC270; if 70 ETC already includes all remaining work, EAC170 only under consistent inclusive basis; do not add open commitment twice. |
| IFX12 | Forecast obligation 80,000 appears as future schedule then issued AR, one source occurrence in forecast; actual collection removes only reconciled amount, assigned rights not unrestricted cash. |

### 10.1 Foundation acceptance matrix (all planned, none executed)

Each scenario needs owner requirement → rule → persistence → API/permission → Development Seed → UX → automated test → real runtime proof → disposition. Mark non-applicable only with reason; prior evidence may be reused if current final change does not invalidate it. Tests below extend, not replace, Construction and Real Estate acceptance sets.

| ID | Required behavior / negative path | Proof owner / scope |
|---|---|---|
| IFA01 | Registry resolves two recognized profiles, rejects unknown/version mismatch, validates full DAG and missing dependency. | Platform registry, unit + actual deployment |
| IFA02 | General ERP tenant no selection retains same authorized navigation, existing tasks and data. | regression real browser/API |
| IFA03 | Preview actual transitive dependency closure and optional reasons; no write, no grant or activation side effect. | Platform DB/API + UX |
| IFA04 | Banking prerequisites POS/Payroll/HR disclosed; missing grant blocks actual required operation; no fake roles/modules. | dependency and commercial integration |
| IFA05 | Both profiles select same shared owner; one provisioning effect with stable version; no duplicate template. | concurrent DB/owner integration |
| IFA06 | Outsourced developer has no Construction entitlement, can complete allowed developer core workflow after required owners ready. | RE runtime + dependency guard |
| IFA07 | Contractor without RE entitlement uses full construction path, no real estate route or permission grant. | Construction runtime |
| IFA08 | Tenant mixed A and B legal entities and branches; no cross-entity access or financial aggregation. | RLS, API and browser |
| IFA09 | Latest snapshot removes grant, older valid cannot restore; expiry and invalid/equal-version conflict fail safe. | entitlement store/enforcer/effective access |
| IFA10 | Purchasable absent/unknown lifecycle fails closed consistently; core explicit defaults remain. | backend/frontend parity |
| IFA11 | 101+ module instances, relevant entity override beyond first page, exact status matches endpoint. | real PostgreSQL/API |
| IFA12 | Concurrent tenant-null instance creation normalized unique; duplicates reported safely during migration. | migration/DB constraints |
| IFA13 | Preview stale after graph/entitlement/owner change, confirm rejected with current diff; no partial effects. | API/UX |
| IFA14 | Same key same result; different payload same key conflict; new key same semantic target no duplicate. | durable operation |
| IFA15 | Restart between owner effect and checkpoint; resume reads actual outcome, no second provision/transaction. | real process fault injection |
| IFA16 | Worker lease expires, stale worker blocked; new worker reconciles; unknown vs failed visible. | multi-worker/recovery |
| IFA17 | Required go-live check pending prevents Ready; approved owner completion advances exact step. | lifecycle/runtime |
| IFA18 | Upgrade retains existing edited template, no duplicate categories/contract rewrite. | owner data and UX |
| IFA19 | Remove selection does not delete or deactivate; hard dependents/open obligations prevent unsafe deactivation. | lifecycle owner |
| IFA20 | Authorized read-only history and blocked ordinary mutation under current policy; revocation handled explicitly. | API/deep link/exports |
| IFA21 | Narrow role sees authorized task and no unrelated menu; direct unauthorized URL and API denied. | access registry/real browser |
| IFA22 | Scope race, stale responses and draft recovery, no cross-scope data display or submission. | browser + real API |
| IFA23 | One receipt multiple targets, partial and excess allocations, same-party/control/currency guard; replay/correction. | Payments/Subledger + GL |
| IFA24 | Lost response after receipt, retry same original, unapplied state truthful; no duplicate cash. | Payments real-stack |
| IFA25 | Incoming/outgoing instrument intake, deposit, clear, return, replacement and batch replay; approved accounting vectors. | Payments/Banking/Ledger |
| IFA26 | External payer and owner-direct settlement, custody AP and broker remittance; no fictitious cash/duplicate costs. | SF02/SF05 owner proofs |
| IFA27 | Ordinary expense direct under policy, configured approval honored, two equal advance issues distinct, return and AP settlement. | Expenses/Payments |
| IFA28 | Service subcontract certificate genuine Purchasing effect; no fabricated receipt; stock owned/nonowned custody correct. | Purchasing/Inventory/Projects |
| IFA29 | Both construction invoice paths and distinct property source; whitelist/SQL provenance, correction/replay/rollback. | Invoicing/Tax/Ledger/Subledger |
| IFA30 | Retention/advance and property deposit/schedule distinct, owner-approved tax/recognition vectors. | finance policy + real posting |
| IFA31 | Mixed self-performing project and outsourced project costs source-once, commitments actualize and correction reconcile. | Projects/Accounting |
| IFA32 | Unit allocation conservation, sold-unit correction and period control; no duplicate ledger. | RE owner + Accounting |
| IFA33 | Forecast due/issued/collected/restricted identities no double counting; missing source explicit and drill-through. | Banking/Planning/Analysis |
| IFA34 | Evidence verified, optional approval and owner-derived work, external party no fake identity. | Platform/Support |
| IFA35 | Opening import replay and partial row correction, ledger control reconciliation; no historical fake transactions. | migration owners |
| IFA36 | Arabic RTL + English LTR, keyboard, responsive, necessary fields, no list/form mix, all states; actual 7 gates. | UX real-stack + inspection |
| IFA37 | Restore/restart under approved operational test, operation and source reconciliation, no duplicate. | release/ops |
| IFA38 | All previous scenarios retain IDs, explicit independent/deferred/blocked status, current evidence after final change. | mission lead |

Performance and human acceptance: representative small operator and meaningful scaled seeded dataset, e.g. multi-site, multi-phase and 100+ scoped instances for known pagination risk. Use actual current project development/disposable DB guidance; no invented throughput/latency guarantee. Measure owner calls, query plans and bounded list performance under relevant load; no arbitrary high-scale redesign. Target daily receipt 30–60s, find unit 30s, 20 ready cheque rows 3 minutes as earlier RE04 hypotheses, not measured results. Test real operators from both sectors and ordinary ERP users with actual anonymized workflows; capture completion/time/error/duplicate-entry and external spreadsheet need, review not just speed. Pilot approval distinct from engineering gate. No system/runtime tests performed in this design task.

## 11. Freeze and implementation order

The next mission is Final Design Freeze, not coding all drafts at once. Resolve precise owner changes, launch policy and scope with evidence; user does not need to choose technical internals. Specialists prepare choices and business implications; Product Owner approves scope and material commercial/policy decisions. Independent work can be authorized separately when it does not depend on unresolved policies. Do not call a full vertical complete if a required workflow remains gated.

| Gate | Closure deliverable and accountable owner | Blocks |
|---|---|---|
| IF-G01 | Actual registry DAG and approved package entitlement/commercial scope, FG07 owner evidence and regression; Product/Platform/owners | activation/packaging freeze |
| IF-G02 | Latest verified grant, lifecycle owner wiring, durable operation, unique scope, exact projection and frontend parity; FG02–06 actual integration tests and owner contract | new profile activation and access |
| IF-G03 | Exact profile registry/version, physical DDL, migration/RLS, API/permission IDs, owner readiness contracts, upgrade/removal policy, settings UX and seed | M2 authorization |
| IF-G04 | Approved external settlement/custody/AP/transfer/remittance vectors and ordinary guard preservation | SF02/SF05 regulated effects |
| IF-G05 | Instrument owner exact DDL/API and incoming/outgoing financial clearance/return policy and actual bank evidence | SF04 complete effect |
| IF-G06 | Country, invoice/recognition/tax/retention/advance/fee/rights and statutory reporting policy with qualified evidence, exact source path and corrections | SF07/SF13, regulated effects |
| IF-G07 | Stock ownership/custody and actual labor/equipment, project actuals/classification, property allocation and commission semantics, approved source and correction vectors | SF01/06/08/09 effects |
| IF-G08 | Final exact cross-owner DTOs, permission/manifest changes, semantic event and transaction graph, OpenAPI, migration and regression trace, canonical owner pack amendments | affected implementation authorization |
| IF-G09 | Representative real anonymized contractor and developer records, human UX trials, agreed cutover/restore/security and local compliance, actual final runtime evidence | commercial pilot/release claims |
| IF-G10 | Reconcile all three packs and Master Plan; freeze decisions and closure ledger with product owner; exact mission authorization and exclusions | full integrated mission start/complete claim |

Recommended internal sequence after freeze and explicit Product Owner mission authorization: W0 exact pack/owner amendments; W1 Platform/registry/lifecycle fixes and minimal composition; W2 genuine common owner gaps (Projects/Expenses/Payments/Subledger, ordinary Inventory/Purchasing, Invoicing and Accounting as applicable, plus any separately authorized consequential capability); W3 Construction vertical end-to-end (C01–C09) with common owner evidence; W4 RE vertical end-to-end (R01–R10) including outsource/self-perform and mixed; W5 shared regressions, cutover/restore and human pilot. An unresolved specialist, legal, financial, commercial or owner-policy decision blocks only the operation requiring that decision; independent engineering and ordinary supported ERP operations continue. Each slice has a meaningful task and proof, not separate repeated Product Owner approvals. A common extension can be implemented with first consuming vertical if simpler, but owned once and tested for second. No second Agent duplicates an already closed SF ID. Do not implement all optional dependencies simply because mentioned. Maintain a compact single mission checkpoint and coverage ledger for authorized scope; for parallel review use bounded independent read/QA only if available, no overlapping mutation. Follow current AGENTS git/CI rules and the explicit mission Git boundary. Run focused tests during development; full applicable current gates after last relevant change, inspect final browser evidence. Report actual commands PASSED/FAILED/NOT RUN; no mock substituted for real frontend/API/PostgreSQL and canonical Development Seed. A docs-only delivery does not require runtime execution. Use COMPLETE only when all authorized scope and evidence closed; otherwise explicit NOT COMPLETE/BLOCKED/INTERRUPTED per root rules. Never silently reduce scope or repeatedly ask user to approve small internal steps.

## 12. Traceability and source precedence

Crosswalk below is a mapping, not closure evidence. The two vertical documents retain their complete acceptance scenarios, commercial and UX oracles (including all 136 RE predecessor scenarios and 16 new technical cases in the RE pack). Do not copy them into new competing specifications or renumber them. Reopen originals during freeze; map every affected test to common evidence as well as its distinct sector effect. Construction and property-specific lifecycle, rights, booking and certificate tests remain vertical responsibility.

| Prior Construction gap | Prior RE gap | Foundation owner / distinct vertical boundary |
|---|---|---|
| G01 | RG01,RG10,RG13 | SF01/SF08; rights and legal hierarchy distinct from site/WBS |
| G02,G03 | RG10,RG14 | SF02/SF14; employee advance not property deposit |
| G04 | RG05,RG06 | SF03/SF04; site funding vs buyer obligation |
| G05 | RG08 | SF05; lawful party roles and approved financial facts |
| G06 | RG10 | SF06; property units not material stock |
| G07 | RG10 | SF06/SF07; genuine certified services and ordinary outsource procurement |
| G08 | RG04,RG07 | SF07; distinct source routes per obligation |
| G09 | RG07,RG08,RG09 | SF07/SF13/SF05; retention not deposit, broker commission separate |
| G10 | RG10 | SF09; actual owner facts not mandatory payroll in outsource case |
| G11 | RG13 | SF08/SF10; distinct project/contract/collection closure |
| G12 | RG13,RG14 | IF01–04, IF07–09, SF11/SF12/SF14 |
| — | RG02 | CRM/Directory reused, sector owns EOI and referral rights |
| — | RG03 | FinBase/Pricing conventions, property offer and plan owned by RE |
| — | RG11 | SF10/SF05, restricted funds and assigned rights policy |
| — | RG12 | SF11, property handover owned by RE |

### 12.1 Exact predecessor freeze register preserved for reconciliation

The following rows are reproduced from the local draft packs and remain open; wording including any prior source-verification claim is historical draft text, not independent verification by this pack. No fresh official legal/tax verification was performed. The final freeze must obtain dated official evidence and qualified sign-off, not treat these excerpts as approval.

**Construction Pack §16**

| Gate | What is decided here / what remains | Required decision evidence and owner | Blocking boundary |
|---|---|---|---|
| G-F1 Third-party and custody/AP settlement | Dedicated noncash typed finance owner path; standard same-party apply not weakened. Actual journal/clearing and legal basis not yet approved. | Qualified finance/legal reviewer + Subledger/Expenses/Ledger/Payments owner design: principal offset, principal funding, owner-own obligation, custody AP, no duplicate cash/cost, reversals after partial application, FX and legal scope; exact semantic fact/transaction/API/permission mapping. | Blocks actual third-party/custody-to-AP financial effects, not recording truthful observation; essential to full launch. |
| G-F2 Retention, advance recovery and deduction | Commercial calculation and balances specified; financial classification, due schedule and release/correction not signed. | Finance owner golden journal/open-item/tax vectors for both customer/vendor including conditional/unconditional right, partially released/paid/reversed, cap, zero net, material charge, withholding/penalty. Exact Invoicing/Subledger/Ledger owner extensions. | Blocks affected invoice/finalization/settlement and full certificate release. |
| G-F3 Country tax and legal invoice | Use existing Tax/FinBase/Invoicing, no hardcoded statutory rates. ETA announcement/index rechecked, not full country pack legal audit. | Confirm launch country and effective dated local rule: supply-only/labor-only/supply-install, prime/sub, 157/2025 transitions and later rules, dates, e-invoice, advances, tax/withholding, government case, credits/corrections. Qualified accountant/legal review, actual Tax pack coverage and accepted sample documents. | Blocks regulated financial production use; independent design can advance. |
| G-F4 Revenue, agency and WIP | Separate commercial fee, managed spend, cost, invoice and cash. General Projects does not prove full contract accounting. | Applicable standards and jurisdiction, principal/agent, performance obligation/time of recognition, cost/WIP/contract asset/liability, loss provisions where required, tax and accounting policy; determine existing Ledger support or exact approved extension; sign financial vectors. No unsupported claim of IFRS/Egypt compliance. | Blocks accounting recognition claims and release for applicable customers; do not guess from contract label. |
| G-F5 Materials ownership | Four responsibility modes and observation vs owned quantity defined. Current Inventory seam does not establish non-owned custody model. | Inventory owner scope/valuation design, custody/non-owned quantities and consumption/return/chargeback, exact API/SQL/events/permission and tests; check current value-correction/negative stock behavior. | Blocks authoritative custody/non-owned stock effect, not actual observation; must resolve for full launch. |
| G-F6 Time/equipment and owner cost | Site activity specified; avoid double payroll/depreciation. Optional integration source availability not exhaustively validated. | Focused HR/Payroll/Projects time, Service/FixedAssets/Planning actual contract, source fact and approved cost rate/variance/overhead design; precise boundary between operational allocation and GL. | Blocks automated costing requiring unsupported owner facts; ordinary site logs/actual approved source links can be designed. |
| G-F7 Exact code and foundation freeze | Selected source direction and logical schema/permission/API proposals; baseline rechecked; no full DDL/end-to-end audit. | Real Estate design + shared minimal profile/entitlement/activation dependency decision, actual existing owner contract/route/SQL migration manifest checks, document numbering, owner permission/effect rules, finalize precise DTO/OpenAPI/state mappings, EOE My Work adapter verification, exact governance amendments. No speculative platform rewrite. | Blocks coding mission freeze (whole scope) and commercial packaging; source candidates do not prove runtime. |
| G-F8 Pilot and policy validation | Scope grounded in one real sample + public docs; no signed sample contracts/interviews. | Review anonymized actual general contractor, excavation/specialty and management contracts/certificates, country-specific acceptance, user task pilot, owner acceptance and release readiness. Human testing with clerk/engineer/accountant/owner. | Blocks actual product/UX superiority and release claim; desk design not a substitute. |

**Real Estate Pack §16**

| Gate | Required closure artifact / accountable specialist | Effect blocked until resolved |
|---|---|---|
| RE-G01 / RE-F5 | launch country/jurisdiction, seller/land authority, actual permitted release/booking/contract/registration evidence, legal counsel and scoped rights topology | lawful release/effect/registration and overlapping seller scope |
| RE-G02 / RE-F3 | redacted actual amendment/assignment/swap/cancel/notice/refund, co-buyer/succession and transfer/fee authority, legal/finance approval | effective change, release and settlement, no assumed fee |
| RE-G03 / RE-F1 | reporting framework and contract types, legal receivable timing, advance/contract asset/liability, recognition/finance component, exact approved tax/GL/open-item/cost-of-sale vectors and Invoicing semantic path | statutory financial source posting |
| RE-F2 | actual instrument lifecycle/owner DDL/API, custody/presentation/clearance/bounce/replacement/outgoing/remittance, approved accounting vectors and bank evidence, privacy | complete cheque financial effects |
| RE-F3 / Construction G-F1 | actual third-party/agent/recipient/custody and transferable credit/refund semantics, exact owner cap, FX/reversal and noncash accounting vectors | nonordinary settlement/recipient/transfer effects |
| RE-G04 / RE-F4 | Projects/Accounting actual cost sources and classification, borrowing/partner/land treatment, eligible pool/driver/denominator, sold-unit corrections/periods, commission AP/Payroll interface | authoritative statutory costs and commission posting |
| RE-G05 | actual broker agreements, legal eligibility, attribution/dispute, split and staged earning/recovery, owner capability | entitlement/payout where unsupported |
| RE-G08 / RE-F5 | actual restriction/escrow/assigned rights/recipient/remittance and tax/e-document rules, applicable country pack and accounting | affected financial production scope; mandatory feature must be supported or pilot blocked |
| RE-G06 / RE-F6 / Construction G-F7 | final shared foundation, current owner packs/manifest/DAG/typed contracts, concrete physical DDL/precision/migration, lock topology, exact routes/permissions/DTO/OpenAPI/semantic facts/event graph/idempotency results, failure vectors and regression scope | implementation authorization; proposed names are not yet frozen code contracts |
| RE-G07 / RE-F7 / Construction G-F8 | real anonymized developer samples and observed operator workflows, approved pilot policies, usability measurement and human acceptance after real stack evidence | claim of field completeness or commercial readiness |

### 12.2 Master Plan acceptance oracles (preserved)

| Scenario | Required proof |
|---|---|
| A01 | Profile activation idempotent, dependency and entitlement failure recoverable, mixed activity and historical access preserved. |
| A02 | Estimate/BOQ → contract → project → site materials/cost, no duplicate owner facts. |
| A03 | Two successive certificates with previous/current cumulative quantities, partial invoicing and retry; correct approved variation and quantity cap. |
| A04 | Subcontract PO → vendor certificate → AP → payment, no fabricated goods receipt; retention/advance recovery and release reconciled. |
| A05 | Correct a certified/billed work item via authorized owner correction; posted facts immutable, no duplicate invoice. |
| A06 | Two concurrent buyers reserve same unit: exactly one wins; expiry/retry/contract conversion behave correctly. |
| A07 | Signed property contract and schedules reconcile; partial payment and adjustment via authoritative financial owners. |
| A08 | Cancellation/refund and broker clawback preserve history and do not duplicate money movement; release unit only after approved criterion. |
| A09 | Unit allocation pool reconciles, cost changes traceable, approved revenue/cost journal oracle checked independently. |
| A10 | Handover and support link; outstanding blockers visible; do not infer revenue. |
| A11 | Tenant/entity/project/unit unauthorized access rejected across API, navigation, reports, exports and direct IDs. |
| A12 | Opening migration imports prior quantities/contract schedules/balances with zero new historical billing and reconciles against owner source. |
| A13 | Arabic RTL, English LTR, appropriate mobile tasks, clear edit/create separation, accessible workflows, contextual help. |
| A14 | Deployment and applicable country compliance, restore drill and representative user acceptance before commercial pilot. |
| A15 | Specialty contractor starts from a direct signed labor-only job, imports BOQ and completes measurement, invoice, payment and close with no tender or external login. |
| A16 | Mixed execution and split subcontract allocations; distinct owner/subcontract units and rates; both external subcontractors have no user account; independent certificates and partial customer approval reconcile. |
| A17 | Free-issue versus chargeable material and unused returns, owned versus hired equipment: authoritative movement, cost and chargeback reconcile exactly once. |
| A18 | Externally signed or paper certificate recorded internally with provenance, attachments, actor and permission; independent payment conditions, dispute and adjustment preserve history. |

Master A01 and A11–A14 primarily cross-cut IF/IFA; A02–A05/A15–A18 remain Construction; A06–A10 remain Real Estate with shared owner effects. No scenario marked passed.

## 13. Evidence and delivery register

Exact local files reopened for this synthesis: `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md` §§0–5,8–10,14 (selected excerpts); `TODIR_CONSTRUCTION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` §§3,15–16 and index; `TODIR_REAL_ESTATE_DEVELOPMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` §§3,15–18, index and preserved freeze rows; `TODIR_REAL_ESTATE_DEVELOPMENT_CODE_GAP_AND_INTEGRATION_RESEARCH_05.md` gap headings and shared crosswalk. Source coverage is targeted foundation reconciliation, not a fresh full audit of all ten research files. The two packs incorporate their own full predecessor trace and source registers; those references remain binding for freeze. No actual developer internal samples; construction workbook findings are inherited from Construction Pack, not newly inspected. No public-source recertification in this repository-focused synthesis. Use official current jurisdiction evidence at policy freeze.

Current direct repo excerpts and manifest observations at [4ae3acd3](https://github.com/ahmedAbdelal96/todir-erp/tree/4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10):

| File | Actual inspected evidence |
|---|---|
| `docs/adr/entitlement-activation.md`, `docs/platform/entitlements.md` | Separate entitlement vs activation; signed tenant snapshot; explicit optional capability resolution |
| `docs/adr/module-manifest-registry.md`, `docs/adr/module-schema-boundaries.md`, `docs/platform/module-lifecycle.md` | Registry, DAG, owner/schema isolation, idempotent resumable provisioning and retained data |
| `backend/Core/Modules/ModuleSystem.cs` | L9–62 registry; L69–77 status; L100–247 contributor, in-memory execution, lifecycle and impact |
| `backend/Core/Entitlements/Entitlements.cs` / `EntitlementStore.cs` | L8–35 signature, in-memory version and L24 latest store query |
| `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs` | L13–88 lookup, entitlement existence and scoped status; L91–137 fail-closed status rules |
| `backend/Core/Hosting/PlatformHostingExtensions.cs` | L378/467–568/658/676 route discovery and first-page status projection |
| `backend/DbMigrator/Database/bootstrap/platform-kernel-schema.sql` | L228 snapshot table, L480–526 instance/operation, L1121–1138 uniqueness; later migration verification pending |
| `frontend/core/runtime/effective-access.ts` | L216–272 operational predicate and status defaults |
| `backend/Core/module.manifest.json` and `backend/Modules/<owner>/module.manifest.json` | 23 inspected owner manifests in §4, current graph subset and paid flags |
| `docs/modules/30_ERP_SAAS_SUBSCRIPTIONS_RECURRING_BILLING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | L38–66 owner boundary, control-plane SaaS billing not tenant subscription |
| `docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md` | L108–132 access and scope lifecycle |
| `docs/engineering/enterprise-operational-excellence/NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md` | L3–38 narrow owner-derived work and notification boundary |
| `backend/Tests/Integration/EntitlementIntegrationTests.cs` | test presence L13 latest snapshot store |
| `backend/Tests/Integration/ModuleLifecycleCoverageAuditTests.cs` | test presence L169/191 missing metadata and lifecycle mutation guard; not executed |

Inherited evidence from Construction and RE packs/Research05 includes actual Payments, Subledger, Invoicing, Projects, CRM, Sales, Banking, Expenses, Purchasing, Inventory, Support, UI seams and test names at their respective pins. Latest previous pack rechecked root/backend/frontend manuals and Skills at this SHA. This turn focused on platform source, not reopening all manuals or verifying all inherited source at this pin. At freeze and coding, inspect current exact source and actual full owner canonical packs and applicable Skills, including backend, frontend, analysis, UX references, Redis guide and navigation contract. Re-run actual manifest validation over full repository, real DB migrations, scope, signature, lifecycle, runtime and regressions. Do not infer current correctness from test names or previous reports.

## 14. Final disposition and handoff

Selected proposals: minimal code-backed profiles, independent entity activity selection, existing signed grant and lifecycle owners, explicit dependency preview, no automatic commercial activation, durable idempotent setup, shared extension register SF01–14, one current shell, separate sector commercial aggregates. Banking hard dependencies and scoped lifecycle/access risks identified; they are not resolved in code. Logical table/command contracts and candidate policies require final owner freeze; no exact migrations, routes or permission catalog modifications made. All 10 foundation requirements, 14 common owner groups, 12 UX journeys, 12 golden fixtures and 38 foundation scenarios are planned and traceable, not executed. Prior sector gate registers preserved. No repository writes, build, DB, API, browser, CI, or human pilot performed. No legal, tax or financial approval or package price chosen. This document is ready as the integrated design baseline for **Final Design Freeze**; not ready as unconditional instruction to implement both sectors. Freeze must close or explicitly bound all IF-G and dependent predecessor gates with actual evidence and canonical owner amendments. Then issue one authorized mission with clear internal sequencing, actual shared dependency contract, retained scope and final acceptance criteria.
