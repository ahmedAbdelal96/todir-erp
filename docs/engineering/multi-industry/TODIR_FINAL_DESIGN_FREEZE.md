# TODIR — Final Design Freeze & Implementation Readiness Register

**Design decision revision:** 1.0 (proposed canonical reconciliation overlay)  
**Date:** 2026-12-13  
**Scope:** Construction + Real Estate Development + minimum Industry Foundation; no additional vertical  
**Repository:** `ahmedAbdelal96/todir-erp`, `dev`  
**Verified branch pin:** `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10` (commit timestamp 2026-12-13 17:59:52 UTC)  
**Disposition:** **DESIGN DECISIONS SELECTED / FULL IMPLEMENTATION FREEZE NOT COMPLETE.**  
**Authorization:** Documentation and reconciliation only. No repository changes, code implementation, commercial entitlement grant, legal certification, or production go-live authorized by this file.

## 0. Executive decision and how to use this document

This is the closing reconciliation of the multi-industry design studies, not another field-research phase and not a substitute for the canonical module packs. It selects one direction where the available evidence permits a design decision, removes ambiguity between the three v0.9 packs, preserves all original scope and acceptance IDs, and identifies the exact remaining evidence needed to permit implementation. A design choice may be fixed while the implementation of its financial or legal effect is still blocked. This distinction is essential: a polished logical design does not establish an executable database migration, an approved journal, or a lawful sale.

The customer must experience one TODIR ERP. Construction is the first vertical; Real Estate Development is the second. They are separate commercial domains and independent customer activities, with shared owner capabilities implemented once in existing modules. A developer may outsource all execution, a contractor may never sell property, and a legal entity may do both. Existing general ERP users must retain their valid workflows. No third paid foundation module. No duplicate ledger, inventory, treasury, CRM, project master, task engine, or subscription system. No mandatory external subcontractor/broker user accounts.

This freeze uses the Product Owner's delegated architectural direction, but does not falsely record formal sign-off on the commercial bundle, launch jurisdiction, tax treatment or financial posting policy. The word `SELECTED` below means the recommended governing design for the revised packs, subject to formal scope adoption; `BLOCKED` means a required condition has not been evidenced; `DEFERRED` means explicitly outside this release candidate, not a failed mandatory feature. `PLANNED` is never a test PASS. No production incident is inferred merely from source-level concerns.

### 0.1 Source precedence and one canonical reference

1. Current repository root/scoped `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, applicable skills, accepted ADRs and existing canonical owner packs govern implementation. Explicit authorized business scope and material decisions must be reconciled with these sources; do not override an accepted ADR silently.
2. The Master Plan v1.1 sets scope C01–C09, R01–R10 and A01–A18; the two vertical design packs specify their business behavior and preserve prior research. The Foundation Pack specifies IF01–IF10 and SF01–SF14.
3. This document selects a reconciliation where those drafts conflict. Record approved decisions in the affected owner pack/ADR and the final vertical packs, then regenerate the trace. It is not a license to implement against competing drafts.
4. Research files are evidence, rationale and acceptance detail. Reopen the actual cited sections, not chat summaries. Historical references to public sources do not imply fresh legal verification. A specialist policy sheet must identify effective law, contract type, entity, actual source, approval and validity dates.
5. In a real conflict, the mission lead writes a concise decision record with old/new wording, affected IDs and evidence; never silently choose a convenient default or drop acceptance scope. The Product Owner approves material scope/price/policy choices; engineering resolves ordinary technical details without approval churn.

### 0.2 Status separation

| Layer | Status at delivery | Evidence needed for next status |
|---|---|---|
| Strategy / design reconciliation | SELECTED | Product Owner adoption in canonical documents |
| Technical contract freeze | BLOCKED | Exact manifests, owner capabilities, DDL, DTO/OpenAPI, permission catalog, state/effect graph, failure vectors and canonical amendments |
| Regulated policy freeze | BLOCKED | Dated launch-country and contract-specific legal/accounting/tax policies, approved golden journals and local document evidence |
| Implementation authorization | NOT GIVEN | Accepted bounded scope and no unresolved prerequisite for that scope |
| Implementation / runtime / human pilot | NOT RUN | Real code, DB/API/browser evidence, operational samples and approved acceptance |
| Commercial go-live | BLOCKED | All required positive scenarios, local compliance, reconciliation, restore, customer and release acceptance |

No `MODULE COMPLETE`, `IMPLEMENTATION READY`, `FINANCE APPROVED`, production-ready or customer-pilot claim follows from this delivery. If all required work is intended as one integrated implementation mission, its start gate remains blocked. Separately authorized independent work may proceed only against an exact owner contract and without pretending to satisfy the blocked positive outcomes.

## 1. Product scope freeze

| Decision | Selected scope | Exclusion / guard |
|---|---|---|
| D01 | Phase 1: Construction, Real Estate Development only; one modular monolith and one existing shell | No new ERP fork, generic industry framework, property leasing or brokerage marketplace |
| D02 | Construction C01–C09: specialist/main contractor, mixed execution and management-fee/cost-plus as defined in the pack | No advanced claims adjudication, BIM/EPC planning suite; no forced tender or subcontractor login |
| D03 | Real Estate R01–R10: land/development hierarchy, ready/off-plan commercial sale, EOI/offer, reservation, contract, schedules, lifecycle, collections, commission, cost, handover and migration | No rental/facility-management engine, mortgage origination, external marketplace or full securitization issuance engine |
| D04 | Full intended scope includes routine and exception workflows, including real retrospective recording | Never require fabricated quote/PO/stock receipt/payment/approval to record an event; observation without lawful effect is not completed accounting |
| D05 | Egypt-first design/pilot hypothesis, Arabic-market-first, configurable through existing owner policy | Launch country not formally ratified; no hardcoded country defaults or compliance promise |
| D06 | One independent commercial offering per sector; existing modules and activities can coexist | No implicit package price, purchase, entitlement, role grant, or automatic shared-owner deactivation |
| D07 | Native TODIR UX, direct routine operation under authorized policy; meaningful exception decisions only | No universal approvals, no mandatory portal, no technical fields, no parallel Excel workflow for supported work |
| D08 | Shared functions implemented once by their existing owner; sector-specific commercial terms and rights stay in sector | No generic Contract aggregate or horizontal module dependency on a sector |
| D09 | Source-led, effective-dated, immutable history; owner corrections, controlled imports | No historical re-posting, destructive opening reset, silent rate rewrite or fake data |
| D10 | One closure mission and one subsequent authorized integrated implementation mission with internal waves | No repeated minor approval cycles, no scope cuts to reach green builds, no separate implementation of the same SF group |

Material policy boundaries: basic assignment, cancellation/refund, rights allocation, custody-to-AP, cheque handling, retention, and unit costing are part of intended positive acceptance, not optional simply because their accounting/legal approval is absent. An advanced regulated feature (securitization issuance platform, mortgage, external registry integration) remains deferred. If a pilot has mandatory assigned collections or restricted cash, the bounded lawful tracking and owner effect must work, or that pilot is not eligible. Do not redefine a pilot to hide a known requirement after committing to it.

## 2. Ownership, identity and dependency reconciliation

### 2.1 Architecture decisions

| Decision | Selected implementation direction | Owner acceptance consequence |
|---|---|---|
| D11 | `construction` module, `backend/Modules/Construction`, `business_construction`; frontend sector slice using existing structure | C commercial records and site context only; Projects remains project/WBS/cost owner |
| D12 | `real-estate-development` module, `backend/Modules/RealEstateDevelopment`, `business_real_estate`; frontend sector slice `real-estate-development` | R property rights, sale contracts, schedules and commercial allocation only; no unit SKU or FixedAssets workaround |
| D13 | Foundation belongs to existing Platform and horizontal owners, no new industry module/schema outside Platform | Profile definition, selection and apply readiness only; not financial truth |
| D14 | Two recognized code-backed profile IDs identical to sector module IDs; General ERP = absence of selection | Legal-entity selection additive; a tenant's grant remains tenant commercial authority |
| D15 | New sector modules are purchasable, explicit activation and go-live; use existing instance/scope conventions and entity override | No absent-state active fallback for purchasable module; record scope remains entity/branch/project/unit |
| D16 | Use existing shared typed contracts, `public.ts`, actual coordinator and outbox/inbox; owner single writer | No cross-schema writes/reads, cross-owner internal imports or browser saga |
| D17 | Keep technical, operational and commercial dependency graphs distinct | No hard-edge bypass; remove an edge only after owner-approved verified refactor |
| D18 | Shared role/permission and navigation registry; profiles prioritize permitted destinations only | No profile ACL, duplicate task menu, role-specific fork, or scope leak |
| D19 | Support owns cases, Service owns authorized work orders; property handover and construction commercial closure remain distinct | Link typed evidence and enforce current buyer/owner visibility; no portal reuse that leaks old buyer data |

Module IDs match the inspected manifest schema pattern. Paths/names for the new modules are design selections, not existing registered modules. Confirm layer/type/lifecycle semantics and runtime wiring before inserting manifests. The full repository tree listing at the pin was not truncated; the existing module packs are numbered 04–32 and neither new vertical manifest exists. Reserve **candidate** numbers 33 (Construction), 34 (Real Estate Development) for the canonical packs only after a fresh registry/document collision check and Product Owner's scope acceptance. No number is allocated in Git by this document. Foundation and freeze belong in the existing architecture/engineering documentation structure, not a third `docs/modules/` commercial pack.

### 2.2 Selected dependency and readiness policy

The drafts differed on what should be a direct hard dependency versus a task prerequisite. Resolve as follows: retain Construction Pack §3.1's selected direct hard roots for its full integrated domain; retain RE Pack §3's minimal direct hard roots for property identity and rights. Both full operational bundles must also pass a **business capability readiness matrix**, even when a provider is technically optional. A minimal installed vertical is not marketed as full scope. This deliberately separates technical availability from commercial entitlement. Do not use optional provider resolution to circumvent a missing legally necessary owner capability.

- Construction candidate direct hard roots: `platform-kernel,projects,directory,catalog,finbase,purchasing,inventory,expenses,payments,invoicing,subledger,ledger,tax`. Banking and Accounting are required for the full financial/reconciliation scope; their exact task availability is checked before go-live. CRM/Sales are optional tender/lead integrations, not prerequisites to record signed work. Planning, Analysis, Payroll, FixedAssets, Service as needed for actually authorized forecasting, time/equipment or service tasks.
- Real Estate candidate direct hard roots: `platform-kernel,directory`. Full intended operational roots additionally include `projects,catalog,finbase,pricing,tax,invoicing,ledger,subledger,payments,banking,accounting,purchasing,crm,support` (for the CRM and after-sales requirements). Inventory only for actual materials, never property units; Expenses for actual site spends; both can enter the transitive graph. Service when actual service work orders are required; Planning/Analysis when that approved functionality is used. Construction is optional even if the developer uses Projects. Sales quote handoff is optional and is not a second property offer authority.
- Mixed entity: union of required roots, owner activation once, separate sector entitlements and contracts. Multiple entities: entity readiness and business rights checked separately. Existing owner masters remain existing owner scope; no arbitrary duplication of tenant Directory parties. An entity override cannot grant an unlicensed tenant module.

The actual manifest graph wins until amended. At the inspected pin Banking -> POS + Payroll; Payments -> Expenses -> HR. These can force additional paid prerequisites even though the operator does not need the POS or payroll screens. The chosen resolution is **evaluate and narrow genuine optional edges at their owner, only if code, registrations, migration, seed, runtime and existing POS/payroll/HR/banking regressions prove it safe**. Keep the edge if the evidence fails. In that case the approved commercial package must include required entitlements or the full profile remains blocked. No implicit license, hidden activation, or free paid feature. Do not change the graph merely to hit a packaging target.

A deployment can contain binaries/schema for an inactive provider, but that does not authorize its capabilities. Use actual scoped resolver, explicit fallback, and operational prerequisite validation. Determine whether `ModuleLifecycleService.ActivateAsync` receives tenant or entity instances in the actual persisted workflow; it checks hard dependency Active state, so a preview must use the same authoritative scope semantics. Exact revised roots and `optionalCapabilities` are a technical freeze output, not a claim already applied. The dependency closure in Appendix D is computed from the Foundation Pack's inspected manifest table, not a second registry.

### 2.3 Historical access and wind-down resolution

Freeze one conservative policy: a profile removal is a presentation/configuration removal, never a module deactivation, entitlement cancellation or financial reversal. The existing lifecycle owner separately previews deactivation and hard dependents, open obligations, unconsumed instruments and shared active profile impact. Keep necessary grant and Active owner availability until outstanding required work is resolved; do not use current WindDown as a mutation bypass. Authorized history can be exposed in ReadOnly/WindDown according to actual entitlement policy. Current enforcer denies unentitled purchasable access before lifecycle resolution, so retention of stored history is not a promise of browser access after grant loss. Any post-expiry historical access policy is an explicit Platform/commercial decision, not an informal exception. No deletion or silent deactivation. Prove read-only and ordinary mutation denial, correct export permission and actual grant revocation. If the customer is contractually entitled to finish collections or other continuing obligations, adopt a narrowly authorized owner path or maintain the required grant; full freeze cannot proceed with an undefined rule.

## 3. Platform minimum contract and source-confirmed investigation queue

### 3.1 Decisions for the smallest shared foundation

Select Foundation §§5–6 code-backed registry/version/digest with Platform ownership. Reuse existing Settings and module instance/operation infrastructure. If actual existing persistent operation model cannot express profile plans, add only `platform.industry_profile_selection`, `platform.industry_profile_apply`, `platform.industry_profile_apply_step` per Foundation logical schema. These names are reserved candidates pending actual migration and owner review, not assertions of existing tables. No industry profile column or table in every business module. One row per tenant/entity/profile, stable revision and digest; one consequential in-flight plan per entity. Steps are finite owner actions, not arbitrary dynamic workflows. Version changes preserve historical definitions and actual customer edits. No templates creating real transactions, prices or legal policy.

Confirm preview with current entity, registry digest, profile revision, entitlement revision, owner readiness versions and explicit choices. Preview is read only and its fingerprint is not an access token. Confirm is the sole consequential command; it revalidates all authority and versions. Use stable operation key/payload hash, stable owner semantic step keys and current permission. In a mixed setup share owner prerequisites across entities according to their actual scope. A plan cannot set `module_instance.status=Active` directly; only lifecycle owner does so. State must distinguish requested, waiting go-live, running, confirmed, partial, uncertain, failed, ready and removed; do not show Ready because a selection row exists. A retry retrieves confirmed owner result before retrying unresolved steps. An expired lease cannot permit stale writes. No blind retry on uncertain financial results. Profile removal has a separate explicit preview and owner impact check; upgrade is a three-way template diff, never destructive overwrite.

Platform API surface: definition/current selection read, preview apply/upgrade/remove, confirm, operation read and resume. Use existing admin/Settings API conventions with exact current route and permissions determined from live owner code. Existing lifecycle impact and deactivation path is reused. Do not create new public tenant selector or secret-bearing client response. Browser never supplies tenant identity; valid entity and membership come from current trusted scope. `profile.manage` or an equivalent approved admin permission does not imply owner data mutation. Owner actions use typed narrow authorization, actor/correlation evidence, and actual owner permission or a deliberately approved scoped service action. No generic superuser delegation.

### 3.2 FG01–FG10 closure queue (not yet executed)

| ID | Evidence and selected fix criterion | Exact proof required |
|---|---|---|
| FG01 | `ModuleSystem.cs` registry rejects cycles, validates dependencies. Keep registry authoritative. | Full actual graph and manifest validator, missing capability behavior, no reverse owner edge. |
| FG02 | At pin `NpgsqlModuleLifecycleEnforcer.cs` L52–65 checks any unexpired snapshot containing module; `EntitlementStore` latest lookup documented in Foundation. Choose latest verified installed grant only. | v10 grants Projects, v11 removes while v10 valid: deny mutation; invalid signature, expired latest, wrong tenant, equal-version conflict, same snapshot replay; verify ingestion/storage/guard parity, not merely HMAC helper. No fallback to v10. |
| FG03 | `ModuleSystem.cs` L113–114,139–195 uses process-local execution/locks. Existing SQL operation table is evidence, not proof of production durable resume. | Inspect wiring and persist owner result checkpoints where absent; kill process before/after owner commit, restart and competing worker; same outcome once. Distinct-key same semantic operation does not duplicate activation. |
| FG04 | `platform.module_instance` nullable scope + ordinary unique constraint in inspected bootstrap. Select explicit normalized tenant scope plus unique tenant row and entity uniqueness (partial indexes or equivalent accepted actual representation). | Inspect all forward fixes and live duplicates first; report conflicts, no silent merge; verify migration on nonempty DB, concurrent tenant scope create and distinct entity overrides. |
| FG05 | Effective access reads first 100 rows, backend direct scoped lookup. | Exact scoped query per all relevant manifests; >100 instances late override; projection equals endpoint; explicit missing vs blocked/unavailable. |
| FG06 | Frontend entitled + unknown/absent status can fall through to allow in inspected helper. | Explicit server-resolved valid core defaults only; unknown status fail closed, narrow role and direct URL/API tests, scope transition race and cache invalidation. |
| FG07 | Banking/Payments/Expenses hard dependency tension. | Confirm actual call graph and registrations; safe owner amendment or retain edge and include prerequisite grant; ordinary banking, POS, payroll and expense regression. |
| FG08 | Existing GET admin/effective access evidence, no complete admin mutation path proved. | Discover real control-plane/provisioning command and reuse; if absent, minimal Platform owner amendment; no new billing engine. Module 30 handles tenant-business recurring contracts, not TODIR licensing. |
| FG09 | Existing EOE owner-derived work architecture is bounded first slice. | Use only actual registered adapter/notification capability; do not infer unified inbox availability; task completion via owner state; event replay and privacy. |
| FG10 | Owner extension groups mapped in Foundation and vertical packs. | Single authoritative SF register, amendment and cross-vertical evidence; no duplicate owner change. |

FG02–06 are source-level risks or hypotheses until full actual migrations/service registration and runtime evidence confirm a defect. Preserve ordinary ERP behavior. They are not a blanket instruction to refactor security or runtime outside the affected scope. Confirm existing fixes first; if already corrected, record evidence and do not reimplement.

## 4. Construction-specific decision freeze (C01–C09)

| ID | Selected design and reconciliation | Mandatory effect / remaining gate |
|---|---|---|
| C01 | Optional tender/estimate revision and work-item resource analysis; actual external signed work recorded directly. Work items distinct from Catalog SKUs. | No mandatory Sales quote or fabricated estimate; accepted version retained. |
| C02 | Construction owns contract and signed line revision/variation; stable line identity across versions. Projects link WBS and budget/change references, not second commercial contract. | Prior certified amount immutable; proper linked correction if retroactive. |
| C03 | One Projects project, sites/work packages link to WBS and actual store if necessary. One default site/work package for a simple job. Self/external executor modes independent. | Source-once costs and commitments; G-F5/6 and IF-G07 for nonowned materials/automated cost effects. |
| C04 | Measure physical fact once; allocate separately to client and subcontract perspectives; freeze previous/current/cumulative certificate with approved line caps. | Cumulative delta calculation on authoritative prior baseline; customer invoice only via §4.1. No automatic billing from activity. |
| C05 | One canonical Purchasing PO/commitment per subcontract baseline, explicitly bounded split/line mapping only when required. Construction owns technical certificate/eligibility. | Approved service amount routed to purchasing payable source; no phantom goods receipt, duplicate commitment or forced external account. |
| C06 | Commercial advance/retention/fee/deduction events and release balances distinct from finance. | G-F1/2/3/4 finance vector gate; actual legal/tax/GL/AP/AR by owners only. |
| C07 | Corrections and claims versioned, disputes visible. Final certificate does not silently settle retention/advance or erase unresolved items. | Close requires actual owner reconciliation or authorized explicit outstanding disposition; no posted deletion. |
| C08 | Portfolio/site statement separates contract, measured, certified, billed, actual collection, actual cost, commitments, EAC and managed spend. | Each figure source and scope; cannot infer margin from customer certificate less subcontract amount. |
| C09 | Opening migration for signed contracts, prior quantities, advance/retention/certification and reconciled owner openings. | Zero new historic invoices/cash; ambiguous data quarantined with truthful context. |

### 4.1 Single construction billing path

Preserve the selected upstream path: Construction approved customer certificate -> typed extension of Projects billing request -> `projects` Receivable source -> Invoicing owner -> Tax/FinBase, Ledger and Subledger effects. Project customer/branch/currency and contract-party mapping must match actual contract; current project charge path is not proof of support for multiple client agreements, negative corrections, deductions or retention. Freeze semantic purpose per certificate/approved billable segment and exact owner line/version, partial invoice allocation and correction evidence. If actual Projects contract needs extension, amend Projects before implementing, do not add parallel `construction` invoice source. Downstream: Construction approved subcontract certificate -> Purchasing canonical commitment and eligible certified service amount -> `purchasing` Payable source -> same financial owners. Never create an Inventory receipt for a nonstock certified service. Both sources preserve existing authorizations, invoice provenance and owner financial semantics. Separate physical measurement from certified/approved/scheduled/issued/settled. Prior certificate and already consumed source lines cannot be reused to invoice twice. The existing Invoicing mapper accepts `projects` Receivable and `purchasing` Payable; required certificate-specific capability and financial mapping remain technical/policy gates.

Commercial oracle for a 300,000 contract, 60,000 advance, approved example 20% recovery and 5% retention: cumulative 100k/250k/300k -> current 100k/150k/50k, recovery 20k/30k/10k, retention 5k/7.5k/2.5k, commercial net 75k/112.5k/37.5k. Net 225k + original advance 60k + eventual retention release 15k = 300k before other effects. These percentages are fixture terms, not jurisdiction rates or approved journal/AR/AP posting. Retention can be conditional or due; tax bases and control accounts are not determined by this arithmetic. Advance recovery cannot exceed actual eligible unrecovered credit. A release or correction uses original source, lock, remaining cap and approved owner effect; zero-net certificate remains truthful rather than fake invoice. Validate both upstream and downstream independently.

### 4.2 Four material/funding modes and source-once costing

Do not collapse owner-provided free issue, chargeable owner-supplied material, company-owned stock and direct external responsibility into ordinary inventory. Inventory owns real stock and valuation. Non-owned quantities require explicit custody capability and no company valuation unless lawful ownership/effect changes. Site material observation can be recorded with evidence, but cannot report stock authority before owner implementation. For hired equipment or external crews use real Purchasing/Expenses source, not employee payroll or FixedAssets creation. Payroll/time/depreciation allocated once from actual owner facts under approved policy. Actual wages or equipment paid are not automatically additional project cost if already accrued.

Custody example: issue 20k to site employee; legitimate expense 7k; settle existing supplier AP 9k; return 2k; remaining custody 2k; net company cash out 18k; new expense only 7k before approved classifications. Ordinary employee advance application against an expense is not proof of custody-to-AP settlement. Require typed Finance owner event for each effect, preserve AP settlement vs expense, do not create a fake expense to reduce advance. External owner payment on contractor's obligation is distinct from owner paying their own vendor: company cash remains zero unless actually moved. Approved noncash offset reconciles actual principal/obligations; owner-own managed spend is informational, not company AP or cost. No implied agency accounting from a label.

## 5. Real Estate-specific decision freeze (R01–R10)

| ID | Selected design and reconciliation | Mandatory effect / remaining gate |
|---|---|---|
| R01 | Property hierarchy/identity and explicit commercial right atoms/slots, with release, readiness, contract, possession and registration as orthogonal states. | Sector-exclusive claim at DB transaction, lawful rights authority and topology evidence RE-G01. No Inventory SKU decrement. |
| R02 | Sector-owned offer/price and installment-plan versions; reuse FinBase currency/rounding and Pricing only where actual semantics match. | Server preview and immutable signed terms; no repricing old contracts, no client-authoritative calculations. |
| R03 | CRM lead/activity and Directory party reused; EOI before unit allowed, optional booking. | Exclusive reservation with DB clock, paid/disputed protection, stable confirmation/retry. No fake hold for deposit. |
| R04 | Actual signed contract recorded directly with buyers/roles, frozen terms and schedule. Separate signed-recorded from legally effective. | Legal authority, actual terms and finance readiness; no invented prior quote, hold, AR or revenue. |
| R05 | Contract schedule is commercial truth; actual issued invoice/open item/payment/application owner truth separately linked. | Collections and instruments use shared owners, schedule/AR/actual cash distinct. Regulated schedule posting gated. |
| R06 | Typed amendment, reschedule, early settlement, area change, assignment/swap/cancel/refund; immutable versions. | Atomic rights transition as required, explicit legal effect and financial owner outcomes; no automatic transfer fee, no assumed refund or release. |
| R07 | Broker attribution evidence and agreement, staged earning, payable/payment, clawback distinct. | RE-G05/RE-G04 approved policy; no automatic earning on reservation; optional external broker login never required. |
| R08 | Projects source cost and commitment; RE owns versioned allocation to unit/cost pool; Accounting owns classification, recognition and cost of sale. | Direct + shared pool, driver and denominator, residual, correction/period. No duplicate Project fact, financial balance or FixedAssets workaround. |
| R09 | Ready/inspection/possession and contractual clearance tracked; after-sales via Support and Service when appropriate. | Delivery not necessarily full collection or legal title transfer/revenue; protect customer access on assignment. |
| R10 | Import actual units, contracts/schedules/openings, reconstruct prior history only from supported evidence; portfolio and source drill-through. | Real reconciliation to owner openings, no historical fake posting, no schedule counted twice in cash forecasts. |

### 5.1 One exclusive commercial-right authority

Choose the right atom/slot model in RE Pack §4.2. Represent actual mutually exclusive sale interests: a whole building and its exclusive child units or a bundled and separately marketed garage must contend for the same underlying atoms when legal authority says they overlap. Do not create a universal land registry. Seller/development authority is explicit, with documentary evidence for genuinely independent partner interests. A property ID uniqueness rule alone is insufficient because aliases and overlapping definitions exist. Effective atom membership is immutable while an effective claim exists. Require one current slot per atom within the approved canonical rights scope (not per branch, salesperson, price list or profile). Pre-create slots for released interests and store immutable claim and transition history. Acquire all affected slots in a deterministic order within one owning PostgreSQL transaction, use version and state checks and database time. Recheck authority before commit. Bundle all-or-nothing. Same lock path for expire/confirm, paid/disputed exception, release and swap. A failed contender receives a safe conflict without disclosure of the winning buyer. No client-side reservation or Redis lock as sole authority. Do not use `now()` inside partial unique-index predicates. Freeze exact physical PK/FK and lock topology after legal scope sample and current SQL convention inspection; until then DP-01–03 are planned, not passed.

### 5.2 One property invoice source; no second receivables system

Choose `real-estate-development` as the intended trusted Receivable source code (align with module ID). RE owner produces typed billing intent with stable obligation/version/purpose, approved policy, party/entity and source line IDs. Invoicing creates/finalizes documents through existing Tax/FinBase/Ledger/Subledger coordinated path. No generic `direct` provenance disguise, no Projects customer invoice for unit sale, no Sales quote conversion for same obligation, no use of Module 30 recurring service billing for property title. Mapper and SQL whitelist currently exclude the source; amend both, manifest and owner permission, source provenance, source change marker/read model, correction lineage and OpenAPI/client together; verify current Sales/Purchasing/POS/Projects/Service/direct behavior unchanged. New source code alone does not establish the correct revenue/advance/contract-asset semantics. Approved RE-G03/RE-F1 vectors determine actual legal receivable timing and classification. If full contract is legally unconditional and billed, open items may cover future due dates; if not yet issued or legally due, future schedule stays contractual. Never force all future installments into AR or assume all AR is due now.

Example price 1,200,000, down payment 240,000 including reservation 20,000, then 12 x 80,000. If actual down collected and issued first installment 80,000 with 50,000 actual applied, collected 290,000; first open 30,000; future contractual 880,000; commercial uncollected 910,000. This is an example with stated issuance policy, not a universal posting date. The application to open items is owner truth. Cheque received but not cleared is separate. One payment may cover multiple contracts only within eligible party, direction, entity, currency and control context; preserve unallocated credit and explicit restrictions. Do not require user to reenter contract party or split cash into multiple fake receipts.

### 5.3 Assigned rights, restricted funds, transfer and refunds

Freeze bounded evidence/collection-right handling, not full financing or securitization engine. Record actual legal transfer type, affected obligation lines and effective interval, original/assigned claimant, collector and authorized recipient, restrictions, notice/acceptance evidence, source version, remittance and remaining responsibility. Distinguish assignment of contract from assignment of financial claims. No blanket transfer of title, no cash collection twice, no assignment from UI label without lawful evidence. Detect overlapping current assignments and prohibit ordinary self-collection where not authorized. If a payer remits to agent or financer, record actual recipient; recognize company cash only if genuinely received/owned; keep restricted cash and funds payable onward distinct from unrestricted liquidity. Remittance and refund are actual owner events; their legal beneficiary and accounting must be approved. Noncash transfer of credits between buyers is not a normal cross-party Subledger application; old party items remain historical, approved typed finance effect reconciles transfer and reversals. No automatic release of original unit before legal and rights conditions satisfied. If legal change occurred before finance follow-through, record the actual state and open a specific accountable exception, not fake rollback.

Fresh evidence: the FRA's 2 September 2026 notice specifically addresses assignment terms and buyer notification/payment instructions in developer contracts. Its 3 September clarification says it was not a new prohibition on assignment clauses. This strengthens the required evidence model; it does not approve an automatic rule for every agreement or imply a particular accounting derecognition. RE-G02/08 remain blocked until legal/finance owners approve actual contract and notice cases. See §10.

### 5.4 Cost allocation and decision-useful metrics

One actual source cost fact from Projects/owner, with recognized cost classification from Accounting where required. The sector allocation is a breakdown, not second cost ledger. Allocate each eligible source pool once to valid effective unit/phase recipients by an approved immutable driver snapshot; include unsold and eligible future denominator as policy dictates, explicit unallocated residual, direct vs shared cost, currency/rounding and source correction. A change in area or cost pool after sold units requires new approved delta and period-aware Accounting effect, never overwrite historic cost of sale. Fixture: common 900,000, units 100/200 m² -> 300,000/600,000; direct 50,000/80,000 -> total 350,000/680,000; source total 1,030,000. Allocation method is illustrative, not default statutory cost policy. Land, borrowing, sales/commission, maintenance and shared facility classifications depend on entity activity and approved policy. EAC must distinguish actual + open commitments + additional uncommitted ETC from inclusive remaining-work ETC. Dashboard distinguishes contract sales, due/issued/open/collected/assigned, cash available, cost, revenue and margin, with currency/as-of and source coverage. Missing data not zero. Handover/collection is never automatic recognition.

## 6. Shared extensions: one owner, one implementation, two vertical consumers

The SF register is the single delivery queue for horizontal changes. This table is normative selected direction, not new scope or permission to implement a missing statutory rule. The Foundation Pack §7 remains the detailed source specification. Each shared change requires an exact owner amendment, actual source recheck, dependency closure, and ordinary ERP regression. A common proof can be reused when the current implementation and facts match; each consuming vertical still needs end-to-end proof of its own business outcome.

| SF | Selected owner and contract | Acceptance before reuse | Remaining prerequisite |
|---|---|---|---|
| SF01 | Projects context/cost integration; Directory and Catalog validated references; Expenses/Purchasing/Inventory carry genuine project/task/category/source-line context. | Source-once committed cost, correction, scope mismatch denial; simple site and outsourced development; retain real cost basis. | exact owner dimensions/source line and mapping |
| SF02 | Expenses owns claims/employee custody; Payments actual money; Subledger approved existing AP settlement. Direct eligible spend and genuinely configured approval; no forced fake expense. | Two legitimate equal advance issues are distinct, same replay once; custody return and AP conservation; configured approval honored. | X04/X07 policies and owner semantics |
| SF03 | Payments receipt/completion and Subledger application. One UI entry from authorized contract/project/party, multi-target owner API, stable operation recovery. | One cash effect, partial and excess, safe unapplied balance; 1–50 eligible targets in current owner request; lost response after each step; old workflow preserved. | exact recovery/status and version contracts |
| SF04 | Payments owns cheque instrument lifecycle and intent, Banking owns statement/reconciliation and actual bank evidence. Incoming and outgoing. | Batch, custody, deposit, clear/return/replace, correction and replay, imported bank movement collision; no pending cheque counted as cleared bank cash. | X05 approved financial lifecycle and owner DDL |
| SF05 | Payments/Subledger/Ledger and relevant owners implement lawful external payer/recipient/offset/assignment effect; no general cross-party application. | Company cash unchanged for noncash, principal/beneficiary correct, same-party guard preserved, partial reversal, FX, recipient and control reconciliation. | X04 and X06 |
| SF06 | Purchasing commitment/service acceptance + Inventory actual owned/nonowned custody authority. | No goods receipt for pure service, genuine stocked procurement and cost, free-issue/chargeable return and custody, no property unit stock. | X07 exact material ownership and owner API |
| SF07 | Invoicing source contract, Tax/FinBase calculation, Ledger and Subledger posting. Three selected source paths only (§4.1, §5.2). | Mapper/DDL/provenance/permissions, partial invoice and correction, atomic finalization/replay, no second source per obligation. | X06/X08 approved semantic vectors |
| SF08 | Projects actuals/commitments/EAC, Accounting classification and recognition; sector fee or unit allocation distinct. | Original source and correction conserved, no cost on payment twice, no inclusive ETC double count, sold-unit delta. | X06/X07 approved policies |
| SF09 | Actual HR/Payroll/FixedAssets/Service/Projects cost fact/time/equipment capabilities only where needed. | Source and allocation basis traceable; external crews don't need fake employees; owned vs hired cost and reversal. | X01/X07 source and rate coverage |
| SF10 | Banking treasury/forecast, Planning scenarios and Analysis when applicable; bounded owner projections. | Forecast due -> issued -> settled one source occurrence, as-of reconciliation, restricted rights excluded from unrestricted cash, missing data explicit. | exact dedupe and source coverage; X04/X06 |
| SF11 | Existing Platform files, numbering, approval, communication, EOE My Work owner adapters, Support/Service. | Actual ready attachment verified, no mandatory routine approval, owner work not notification read flag, old buyer and external recipient privacy. | actual EOE/Support/Service capability and approved scope |
| SF12 | Existing API/security/cache/import/seed/runtime; each owner handles its own opening and correction. | Replay/partial/restore, scope negative checks, reconciled opening control balances, no duplicate historic source. | X02/X08 technical contract and migration |
| SF13 | Tax/FinBase/Ledger/Accounting owner policy binding, currency and local compliance; sectors provide evidence. | Approved independent journals, schedules, tax and corrections for real legal contract types; no rate or recognition assumption. | X04/X05/X06/X07 |
| SF14 | Existing Design System, shared components, effective access and task registration, i18n and UX gate discipline. | Actual 7 product gates, full relevant code gates, AR/EN responsive, no duplicate forms or owner logic in browser. | current owner contracts, X08 and X09 |

### 6.1 Payment and instrument implementation choices

At the current pin `PaymentsService.cs` L456–490 accepts a completed payment and 1–50 application lines with same party, direction and currency; it invokes Subledger while payment locked. `SubledgerRepository.cs` L1320–1336 independently validates status, party, direction, polarity, control role/reference/configuration/base currency, amount and FX. Preserve these checks. Current reviewed payment UI has a single application target, and receipt UI has create then complete steps. Select multi-line UI and owner-supported durable receive/complete/apply coordination or resumable owner outcome, not a replacement financial engine. Where a batch needs >50 lines, a single receipt plus explicit server-owned stable sub-batches with conservation and visible partial outcome is the candidate design; no client loop creating receipts and no false all-or-nothing guarantee across separate commits. Confirm exact request/result with owner before implementation. The receipt success state must be based on durable payment result; application success on actual owner applications. If receipt committed and application failed, display receipt and amount unapplied, resume that operation only. Same idempotency key with different payload must fail; different keys for the same semantic effect cannot duplicate the effect. Two unrelated equal payments must remain distinct. Dates, amount scale and currency from backend FinBase rather than hardcoded browser date/precision.

The earlier cheque listing is a projection over Draft/Pending cheque payments, not proof of an instrument aggregate. Select one instrument authority in Payments with typed bank evidence and clearance/return/replacement commands, distinct from actual payment cash and banking reconciliation. Exact instrument identity must account for bank/account drawer/number, direction, legal entity and actual evidence; no naive global cheque number unique assumption. Track custody and disposition separate from payment state and assignment coverage, all with original references. Coverage may be planned before financial application; under an approved policy a cheque receivable or clearing account may exist but it is not cleared bank cash. Return reverses only effects actually posted and adjusts outstanding coverage accordingly. A replacement instrument cannot create a second receipt for the original clearing; no silent editing of returned cheque evidence. No sensitive bank images in generic notifications/exports. X05 specifies required signed owner vectors. Banking reconciliation consumes actual authorized source; never infer a cleared cheque solely from an equal amount in bank statement.

### 6.2 Cross-owner contract and concurrency standard

Use the existing transaction coordinator only when actual participants share the supported transaction and owner semantic path; no global DbContext or cross-schema direct reads. Otherwise, the initiating owner persists typed intent and stable semantic effect references, publishes after commit via existing outbox, consumers use Inbox and owner idempotency, and a scoped durable result/read capability confirms outcome. Record actual committed effect and version, correction/reversal lineage, safe failure and next permitted action. A source event redelivery, out-of-order correction, process restart or worker lease expiry must not create an extra cash movement, invoice, source cost, slot occupation or template. No generic compensation deletes an already posted record. Keep an owner-controlled reconciliation queue with explicit reason, aging and next action; no shadow generic workflow engine. Set server-side expected versions and canonical payload hashes; business event time and recording time differ, posting date is owner policy. Scope must be validated inside each owner operation and before commit; cached front-end data or a profile cannot authorize. Unknown/partially committed state is visible and recoverable; do not flatten to success. Negative gate tests prove refusal, never substitute for required positive owner effect.

## 7. Agent contract: native TODIR and accountable delivery

### 7.1 Mandatory instruction activation and canonical amendments

Before editing, the Agent must open the exact current root `AGENTS.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`; activate `.agents/skills/erp-backend-architect/SKILL.md` and `.agents/skills/erp-frontend-architect/SKILL.md` for combined tasks, and `.agents/skills/erp-analysis-architect/SKILL.md` for applicable analytic work. Read `.erp-frontend/profile.md`, current skill references for UX laws, component architecture, Arabic RTL/i18n, ERP safety, quality gates and relevant domain guides. Reopen canonical module packs and accepted ADRs, architecture, EOE and Redis guide as applicable. Root/scoped instructions govern exact commands and git rules. The freeze is not a replacement skill. Record which actual files/sections were read, not a fictional checklist. The tree at current pin has Sales Pack 14 and HR Pack 17; use actual current filenames rather than assuming older cross-reference examples are accurate. A discovered stale skill cross-reference is resolved in the relevant documentation owner with evidence, not a reason to invent a new pack.

For every changed owner, append or reconcile one precise amendment in the existing canonical pack (Appendix E). Specify business requirement IDs and scope, owner state and exact schema/migration/RLS/precision, DTO/route/OpenAPI/client generation, permission/manifest/dependency, source and semantic facts, idempotency/failure/reconciliation, Development Seed and acceptance. New contracts must have exact names and fields decided and validated before their implementation mission; prior proposed tables/routes/events are not evidence of availability. Existing working behaviors remain untouched unless affected. A complete frozen canonical design must not require the implementation Agent to determine a tax or legal policy on its own. Do not create unrelated new docs, duplicate manual or unapproved module rewrite. Canonical doc changes themselves need separate repository authorization; this file is a downloadable draft.

### 7.2 UX implementation gates

Mandatory Discovery Gate and Pre-Code Card for each new/changed task, using the RE04 and Construction04 journey detail, not a generic template alone. Every screen states user/job, known context and inherited values, minimum meaningful fields, derived outputs, conditional overrides and removed decisions, Arabic/English terminology, lifecycle and permission, six data states, source/authorization boundaries, query-key and invalidation/freshness strategy, correction/retry, seed and real browser evidence. A field without business reason is removed. No tenant IDs, raw enums or manual FK typing. One known entity/branch/party is inherited, not repeated. Existing searchable ComboBox and permissioned Quick Create, money/date/quantity fields, shared ListPage/RecordPage/DocumentPage/Dialog/DataGrid, draft guards, error mapping and fast keyboard navigation. Do not reimplement shared primitives or add an alternate stylesheet/framework. Current corporate palette and shell governed by frontend manual (#102a43 navy, #f0f4f8 canvas, white cards and crisp borders). Independent tasks are registered routes; tabs only within record/workbench, optional visual property board reads the same data as list and isn't the primary mandatory route. List is browse-only, row inspector preserves filters, quick dialog 1–4 fields, medium focused dialog or creation route, complex isolated document/form/grid. No mixed list/form collision. Routine authorized transaction direct by default; only actual company policy or legal/financial gate adds meaningful decision, not mandatory approval. Show real status and owner remediation if incomplete; no fake success.

All seven blocking gates: Product Simplicity, Context Inheritance, Field Necessity, Workflow Efficiency, Market Language, Localization Semantics, Real Product/UX Acceptance. Loading, genuine empty, error/retry, no permission, partial data, stale/concurrency must be distinct. Also distinguish unsent draft, saved draft, pending owner, committed, uncertain, rejected and corrected. Query keys reflect actual material scope; owner invalidates after committed mutation; scoped cross-user freshness per backend contract, not `staleTime` alone. Prefer PostgreSQL/API only for exclusive availability and financial truth until measured cache benefit and verified invalidation; never browser Redis. Reconnect checks durable operation, preserves non-sensitive unsent draft, no offline final posting. Clear/invalidate data and pending access requests on context changes. All navigation/quick actions/search/favorites and direct URL follow shared effective access. No unauthorized record counts/labels in preview or work notification. Arabic market language, bidi isolation and backend-authoritative currency/rounding; no hardcoded copy or literal translation. Keyboard and accessible touch targets. A valid operator must be able to finish supported daily work without parallel Excel; import/export for actual source transfer and audit remains useful.

### 7.3 Acceptance evidence and stop condition

Maintain one mission checkpoint and coverage ledger with original scenario IDs: `requirement -> rule -> persistence -> backend/API -> Development Seed -> frontend UX -> automated test -> real runtime proof -> disposition`. Complete one internal end-to-end journey, continue automatically to next authorized unfinished requirement. A failing in-scope test is a defect to diagnose and correct, not a new Product Owner approval ticket. Use focused tests during development, full current applicable gates after last relevant change, real frontend/API/PostgreSQL and canonical Development Seed, correct scope and owner side effects. Include actual DB migrations forward on existing and clean disposable DB as applicable; restore and restart fault injection; all manifest/architecture/permission/OpenAPI drift; current backend and frontend full release gates, full applicable Playwright suite, localization, API/real runtime and diff evidence; analysis gates where applicable. Open and visually inspect every final screenshot after last relevant change (RTL/LTR, appropriate responsive sizes and state). Exact commands/status/count/last SHA; no mock evidence counted as real, no test skip called PASS. Human pilot separate: ordinary clerk/sales/collector/accountant/manager, small and scaled company, actual anonymized input and exceptions, measure errors, time, assists and Excel workarounds. Retain predecessor task targets as targets not claims.

A failed or missing mandatory positive scenario blocks full completion, even if the safe negative gate is correct and all other work passes. For documentation-only work no runtime execution is implied. Use project final status vocabulary `COMPLETE`, `NOT COMPLETE`, actual blocker or interruption with exact remaining evidence. No push/commit until authorized by actual user and current Git rules. Do not claim multiple agents ran unless they did.

## 8. Final closure ledger (one bounded readiness mission)

The following ten closure work items replace repeated broad research cycles. They **do not erase** original gates: Appendix B preserves the original rows and the mapping below assigns each to required evidence. All are open at this delivery; X10 adoption is dependent on actual closure of prerequisite design items. Runtime/human pilot proof is explicitly later than design. No financial specialist, customer or Product Owner formal approval has been obtained in this turn. No item is marked passed because it has an owner.

| Closure | Accountable owner and exact deliverable | Original gate mapping | Blocks / when accepted |
|---|---|---|---|
| X01 Dependency and offering | Platform + product + Banking/Payments/Expenses/HR/POS/Payroll owners: actual revised DAG, required tasks vs optional owner availability, no paid edge waived, approved entitlements and scope, historical follow-through policy. | IF-G01; G-F7; RE-G06/RE-F6 | Before profile coding/packaging; explicit customer grant, verified dependency regression when changed. |
| X02 Platform guard and durable setup | Platform engineer: FG01–06/08 complete source and actual runtime-path audit; final normalized instance/operation identity, latest verified entitlement, exact admin setup/guard/metadata/permission, durable recovery and scoped projection. | IF-G02/03; G-F7; RE-G06/RE-F6 | Exact proposed migrations/DTO/API/roles and verification plan before authorized foundation implementation; actual runtime proof required before use. |
| X03 Legal property authority and customer lifecycle | Qualified launch-country legal specialist + RE owner: redacted sale/hold/developer authority, property/topology and co-buyer/successor, transfer/swap/cancel/notice/refund/fee/possession/registration terms; signed eligibility matrix and evidence states, lawful rights scope and transitions. | RE-G01/RE-F5; RE-G02/RE-F3; IF-G06 | Before effective rights/change/settlement implementation; no assumed cancellation/assignment fee. |
| X04 Nonordinary settlement and restrictions | Qualified legal/accounting + Expenses/Payments/Subledger/Ledger/Banking owners: third-party payer, actual beneficiary, external principal vs owner-own obligation, custody existing AP, assignment/recipient/credit transfer/remittance, restricted cash and refund. Approved accounting + open-item + treasury + FX/reversal vectors. | G-F1; RE-F3; RE-G02; RE-G08/RE-F5; IF-G04 | Before consequential offset, custody-to-AP, cross-party transfer, assigned collection effects; preserve ordinary same-party guard. |
| X05 Instruments | Treasury/accounting + Payments/Banking/Ledger: actual redacted incoming/outgoing cheque and bank statements, custody/presentation/clearance/return/replacement, date/coverage/accounting policy; exact instrument owner DDL/API/event state and journal vectors, batch/reconciliation. | RE-F2; IF-G05 | Before instrument financial effects; cannot count paper as cleared cash. |
| X06 Country, tax, invoice and recognition | Qualified launch-country legal/tax/accounting + Tax/FinBase/Invoicing/Ledger/Subledger/Accounting + sector owners: applicable reporting framework, country law and effective dates, approved invoice/tax/e-docs, advance/retention/recovery/withholding/penalty/principal-agent/contract asset/liability/WIP/revenue for both sides and property, issued AR vs contractual schedule, financing and adjustments. Exact semantic facts, independent journal and legal document oracles. | G-F2/3/4; RE-G03/RE-F1; RE-G08/RE-F5; IF-G06 | Before regulated posting implementation and launch, no universal rates/recognition. |
| X07 Material, cost and commission | Inventory/Purchasing/Projects/HR/Payroll/FixedAssets/Service/Accounting + sector owners and qualified accounting: genuine nonowned custody and chargeable/free material, supplier service certification, actual cost/labor/equipment, unit pool drivers/denominator/sold correction, land/borrowing and broker agreement/commission earning/AP/Payroll/clawback. Exact source, owner and approved accounting oracles. | G-F5/6; RE-G04/RE-F4; RE-G05; IF-G07 | Before mandatory custody/cost/commission effects; no duplicate cost or fake employee. |
| X08 Exact technical contract and canonical documentation | Architecture + each owner: approved amended packs/ADRs, final manifest/DB physical DDL/precision/lock graph/forward migration, DTO/OpenAPI/permissions/events/idempotency/recovery, source and revision mapping, development seed, tests and cross-vertical trace. Use exact live owner implementation, not guesses. | G-F7; RE-G06/RE-F6; IF-G03/08; technical portions of IF-G02/04–07 | Required before affected implementation mission; review scope and no open design decision delegated to coding. |
| X09 Field validation and release plan | Product/UX/operations + accountant and representative customer team: anonymized actual contractor contracts/BOQ/certs/custody and developer unit/schedule/cheque/contract amendments/collections; human task plan, cutover openings, reconciliation, support/restore/security plan. Later execute real stack and pilot after code. | G-F8; RE-G07/RE-F7; IF-G09 | Design evidence and sample plan before full launch scope adoption; actual final runtime/field proof before commercial pilot. |
| X10 Canonical adoption and authorization | Product Owner + mission lead: accept scope, jurisdiction/cohort, commercial conditions and exclusions, close exact design gates with owner artifacts and file hashes; version final packs, no unresolved mandatory effect; authorize exact repository mission. | IF-G10; G-F7; RE-G06/RE-F6 | Before full integrated implementation start; release separate X09 execution. |

**Exit criteria for one closure mission:** source-backed answer or signed decision for every X item at design layer, exact owner changes written in canonical packs, all dependencies and required positive scenarios mapped to a feasible owner contract, scope accepted. No new all-purpose Research 06. A real external specialist/customer dependency is recorded with the specific evidence requested, why it blocks the effect, accountable owner and independent safe tasks; do not stop unrelated authorized work. Do not ask Product Owner to select SQL column types, journal account codes or other specialist details. They approve business implications and scope, not engineering guesses. In the absence of specialists, maintain blocked state and present the concrete choices requiring their decision rather than claiming final readiness.

### 8.1 Minimum policy evidence sheet (required, not invented sign-off)

Every consequential regulated rule must include: policy ID/version and effective date range; jurisdiction and reporting framework; seller/contract type and parties/obligation/control facts; official source/article and applicable dated amendments; actual redacted example; explicit permitted/prohibited outcome; authoritative owner and API/fact; transaction and base currency, amounts, dates and rounding; independent expected journal legs (account role/control and debit/credit amounts), tax amounts, invoice/credit/AR/AP and schedule, cash/restriction/stock/cost effects; prior/remaining balances and reversals; exact source keys/permissions, evidence attachments; reviewer name/role/date and decision. Approval at design level is not an extra runtime approval for each routine transaction. Where a law requires approval/evidence or company policy configures it, use existing owner workflows; otherwise direct eligible execution.

Required review examples include contractor labor-only/supply-only/supply-install and main/sub certificates with dated pre/post-law conditions, owner-managed fee and direct settlement, custody AP and nonowned issue/return, advance and retention with partial/zero-net/release/correction; developer ready/off-plan contract, reservation before unit, legally issued vs future amounts, partial receipt and return/replacement cheque, assignment/notification/recipient, swap/cancel/refund and commission recovery, shared land and sold-unit cost correction. No sign-off by copying illustrative percentages or debit/credit vectors from generic textbooks. No assumed customer default, cash restriction, interest, tax, profit or fee. External evidence can refine a proposed decision; update the single governing pack and rerun affected trace.

## 9. Execution sequencing and handoff

| Stage | Scope and exit (not separate repeated approval cycle) | Dependency |
|---|---|---|
| F0 — closure mission | Complete X01–X10 design evidence, owner pack amendments and current source contracts; exact launch scope. No unrelated studies. | separate user/repo authorization; qualified external evidence where needed |
| W1 — minimum foundation | Exact Platform profile and FG fixes validated, entitlement and lifecycle/restore, narrow role, mixed entity and ordinary ERP regression. | relevant accepted X01/02/08/10 |
| W2 — common owners | Product Owner-authorized SF01–14 gaps, implemented once at existing owners; adopt ordinary technical contracts and preserve tests. Continue independent ordinary operations while keeping unsupported consequential effects unavailable. | Accepted owner/policy evidence only for each consequential effect that depends on it; X04–08 and P01–15 remain open until actual evidence is accepted. |
| W3 — Construction | C01–C09 full journeys, no mandatory upstream fake paperwork, both billing sides, advance/retention/custody/material/cost and correction, opening migration. | necessary W1/W2 and C policies |
| W4 — Real Estate Development | R01–R10 full journeys, exclusive rights, contracts/collection/cheques/change/commission/cost/handover, outsource-only and mixed; reuse W2 no duplicate. | necessary W1/W2 and RE policies; Construction not a business prerequisite |
| W5 — integration and pilot readiness | All applicable owner/vertical tests and source reconciliation, existing ERP regressions, security/restore, real browser/UX proof after final change, actual human pilot and release approval. | W1–4 and X09 execution |

Prefer Construction first because actual contractor workbook evidence exists and common owners can be exercised there. Do not serialize Real Estate solely because a deferred unrelated optional Construction feature is unfinished; approved independent slices can progress. Do not silently reduce either vertical's full authorized scope. An unresolved design prerequisite blocks only the affected operation; proceed with independent authorized implementation and keep the blocked effect unavailable with its exact dependency recorded. Commercial launch follows a separate human and regulated approval, not green CI alone. No speculative module rewrites, no rollout to additional industries, no automatic subscription purchases.

### 9.1 Implementation authorization checklist (all currently NOT SATISFIED unless marked)

- [x] Original master, two sector and foundation pack files identified, read relevant sections and reconciled; source hash register attached.
- [x] Architectural ownership and selected direction recorded; remaining material decisions explicit.
- [x] Actual branch pin and nontruncated registry/document listing checked; selected code seams rechecked.
- [x] Original acceptance rows/IDs retained and register arithmetic/coverage checked in this file (documentary only).
- [ ] Exact canonical pack/ADR amendments in repo accepted, module IDs and physical contracts validated.
- [ ] Approved operational/commercial dependency and launch country/cohort, policy evidence and specialist signatures.
- [ ] All mandatory design gates closed and traceable, implementation scope explicitly authorized.
- [ ] Implementation, migrations, build, automated tests and real runtime proofs (future mission).
- [ ] Human user acceptance, cutover/restore and regulated commercial go-live sign-off (future release).

## 10. Evidence quality and fresh official-source review

Local design sources were reopened directly (file hashes and section anchors in Appendix A). Current repository dev head was fetched and compared to the foundation pin, unchanged at `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10`. A complete repository tree listing returned `truncated=false` and confirmed existing module manifests and current canonical pack numbers; selected actual code read again at pin, not entire repository audit. Previous foundation/vertical evidence retains its own pin; do not claim all historic source assertions freshly verified. Earlier drafts refer to public legal/tax material; this turn verified the following specific public HTML references as of 2026-12-13, not a comprehensive legal/tax audit. No statute PDF text or national compliance certification asserted.

| Evidence | Source and observed point | Consequence and limitation |
|---|---|---|
| E01 | Egyptian Tax Authority [VAT laws index](https://www.eta.gov.eg/ar/content/qwanyn-aldrybt-ly-alqymt-almdaft) lists Law 157/2025 and Ministerial Decisions 417/418 of 2025, including transitional construction contracts. | Effective-dated contract/document evidence essential. Does not establish a universal rate/base, statutory applicability or approved postings; full text and qualified review required for X06. |
| E02 | IFRS Foundation [IFRIC March 2018 update](https://www.ifrs.org/news-and-events/updates/ifric/2018/ifric-update-march-2018/), real estate contract and right to payment agenda decisions. | Revenue timing depends on contract facts and enforceable rights. Do not derive solely from invoice, progress, collection or handover. Determine actual applicable reporting framework/local rules. |
| E03 | IFRS Foundation [IAS 2](https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/?trk=public_post_comment-text) and [IAS 23](https://www.ifrs.org/issued-standards/list-of-standards/ias-23-borrowing-costs/), official overview search results; [IFRIC June 2018](https://www.ifrs.org/news-and-events/updates/ifric/2018/ifric-update-june-2018/) distinguishes land/building purpose in its fact pattern. | Specific cost identification and qualifying asset/borrowing policy must be evaluated. No claim of applying all borrowing cost or sale land in FixedAssets; actual policy and period/correction vectors required. |
| E04 | FRA [2 September 2026 notice on assignment](https://fra.gov.eg/fra_news/%D8%A7%D9%84%D9%87%D9%8A%D8%A6%D8%A9-%D8%A7%D9%84%D8%B9%D8%A7%D9%85%D8%A9-%D9%84%D9%84%D8%B1%D9%82%D8%A7%D8%A8%D8%A9-%D8%A7%D9%84%D9%85%D8%A7%D9%84%D9%8A%D8%A9-%D8%AA%D9%87%D9%8A%D8%A8-%D8%A8%D8%AC/) and [3 September 2026 clarification](https://fra.gov.eg/fra_news/%D8%AA%D9%88%D8%B6%D9%8A%D8%AD-%D9%85%D9%86-%D8%A7%D9%84%D9%87%D9%8A%D8%A6%D8%A9-%D8%A7%D9%84%D8%B9%D8%A7%D9%85%D8%A9-%D9%84%D9%84%D8%B1%D9%82%D8%A7%D8%A8%D8%A9-%D8%A7%D9%84%D9%85%D8%A7%D9%84%D9%8A/). | Actual market evidence of transferred claims/contract and notification/payment instructions; clarification did not announce a new ban. Require dated buyer notice/acceptance and recipient evidence; no default fee, transfer or derecognition. |
| E05 | FRA [2024 securitization controls notice](https://fra.gov.eg/fra_news/%D8%A7%D9%84%D8%B1%D9%82%D8%A7%D8%A8%D8%A9-%D8%A7%D9%84%D9%85%D8%A7%D9%84%D9%8A%D8%A9-%D8%AA%D9%86%D8%B8%D9%85-%D8%B6%D9%88%D8%A7%D8%A8%D8%B7-%D8%AA%D9%88%D8%B1%D9%8A%D9%82-%D8%A7%D9%84%D8%AD%D9%82/), official result on transferred financial rights. | Supports bounded rights/recipient evidence, not authorization to build full securitization business or specific legal/accounting policy. |

Consumer protection fee/assignment text cited in historical RE studies was not independently verified against an official primary text in this turn. It remains X03, not a statutory feature default. Do not encode any rate or fee based on previous web claims. No new direct field interview, signed developer operational workbook or live competitor test. Existing construction workbook conclusions inherited from their study, not a new audit of the workbooks. Actual tax and accounting sign-off, country rollout, entitlement pricing, DDL/API and tests remain open.

### 10.1 Selected current code anchors

All below use the repository pin above. Current turn directly re-read `docs/platform/module-manifest-schema.json` (ID pattern), `backend/Core/Modules/ModuleSystem.cs` (L14,60,113–114,145,179), `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs` (L52–65,71–88,91–137), `backend/Modules/Invoicing/Services/InvoiceSourceRequestMapper.cs` (L18–29), `backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-z-direct-source.sql` (L10–12), `backend/Modules/Payments/Services/PaymentsService.cs` (L456–490), `backend/Modules/Subledger/Repositories/SubledgerRepository.cs` (L1320–1336), and `AGENTS.md` (L14,44,62,82–85,166,250,355). Other source excerpts (effective access L538–568, module instance SQL, cheque query, component paths, owner contracts and tests) are inherited from the freshly reopened Foundation/Construction/RE packs and their pinned evidence registers; they are not asserted to be newly executed or audited. The Foundation pin matches current dev. Verify actual forward migrations, runtime wiring and complete owner contracts during X08. Test names present in repository are not test results.


## Appendix A. Local source identity and trace anchor

The four primary inputs are local files reopened directly in this turn. Hashes identify the exact inputs to the reconciliation, not accepted repository commits. Read the full relevant original sections during closure, including all domain and acceptance detail not repeated here. No original file was edited.


| Source | Local filename | SHA-256 | Primary anchor |
|---|---|---|---|
| M | `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md` | `31683d1ee731da13a404dc2c32641eea28849b2dbdbd882abc0af3fcde0a85d4` | §§5–10,14; C/R scope and A oracles |
| C | `TODIR_CONSTRUCTION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | `439442ecc22c91346a8db4a8651ad7f3ded618a299394def004ac8f5b5658f8d` | §§2–16,19; upstream/downstream and G-F gates |
| R | `TODIR_REAL_ESTATE_DEVELOPMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | `2056fdded2a09b62942c7f8ad4d34f8e5b7e68a624b7d161ee721dbb75816586` | §§3–17, Appendices A–F; rights and RE gates |
| F | `TODIR_INDUSTRY_FOUNDATION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | `ba6a4c6783fe9455a59d74460977f7414e5ab7b3c80d8e75d4f9b9a4fa7e17bc` | §§2–12,14; FG/IF/SF and IFA/IFX |


## Appendix B. Exact inherited design gate rows

These are reproduced verbatim from the original drafts (28 rows). They are open at design/evidence level and mapped to X01–X10 in §8. Any statements about earlier source checks are historical text, not new verification. Use current official evidence and actual owner sign-off. Do not substitute an owner name for a closure artifact.


### B.1 Construction §16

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


### B.2 Real Estate §16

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


### B.3 Industry Foundation §11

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


## Appendix C. Acceptance and operational task preservation

Original rows below are retained with their original IDs and wording, not renumbered or replaced. This is an acceptance register, not newly authored executed tests. Namespacing by source (M/C/R/F) prevents ambiguity. **All NOT RUN.** 230 acceptance scenario rows (18 master + 22 construction operational + 136 property predecessor + 16 property technical + 38 foundation) and 38 additional golden/business cases (26 construction + 12 foundation). 55 task entries (19 construction + 24 property + 12 foundation). These are distinct trace entries, not a claim of 268 distinct automated tests. Reuse a verified fixture where possible but record each outcome separately; preserve the more detailed source crosswalks in C §19.5, R Appendix C and F §12. No copied row overrides the selected design or signed policy. A previously blocked positive outcome stays blocked until its governing gate is closed.


### C.1 Master A01–A18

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


### C.2 Construction business models BM01–BM10

| ID | Scenario and expected behavior |
|---|---|
| BM01 | Excavation specialist awarded 1,000 m3 at 200 EGP; 400 self, 350 subcontract A, 250 subcontract B; independent rates, assignment totals reconcile, no portal. |
| BM02 | A performs 200 m3 at 130, B performs 100 at 145; client certifies 350 of 400 total measured. Downstream certified gross 40,500; upstream gross 70,000; no automatic inference of net profit or synchronized entitlement. |
| BM03 | Finishes labor-only subcontract uses owner/company-supplied materials. Record custody, issue/return and any agreed charge separately; no duplicated cost. |
| BM04 | Same entity undertakes main contract on project A, works as specialist on B, subcontracts transport on B. Party identities reused; contract-specific roles and scope. |
| BM05 | Management fee on eligible 80,000 out of 100,000 of reported costs at 5% yields a 4,000 fee basis result; exclude 20,000 transparently. Funding, agency and accounting treatment are not inferred. |
| BM06 | Owner pays third-party vendor directly, with company obligation unknown. Save reported payment, no fictitious company cash; finance resolution distinguishes the supported cases. |
| BM07 | Site records extra measured work before agreement. Physical progress visible; financial eligibility follows contract terms and evidence, not automatic invoice. |
| BM08 | Small contractor, authorized owner records straightforward certificate without mandatory tender, requisition, internal approval chain or external login. Company policy may require additional checks, but no duplicate entry. |
| BM09 | Imported existing contract has historical certificates/advances. Reconcile opening states, preserve previous values, don't re-post historical cash or invoice. |
| BM10 | Rate change after certified work; issued certificate retains prior snapshot, new valid claims use revised terms; correction if retroactive terms require it. |


### C.3 Construction financial FIN01–FIN16

| ID | Scenario / oracle |
|---|---|
| FIN01 | 250,000 receipt allocated 50,000 + 180,000, remaining 20,000. One cash effect; concurrent excess allocation fails safely. |
| FIN02 | 20,000 employee advance, 7,000 expense, 9,000 existing AP settlement, 2,000 return, 2,000 custody; cash -18,000; no duplicate cost. |
| FIN03 | Principal direct owner settlement 245,000: offset only with supported lawful basis; AP/AR effect once, cash zero; unsupported path remains reported. |
| FIN04 | Owner-contracted supplier paid directly 245,000: managed cost visibility; no automatic company AP/GL cost/cash. |
| FIN05 | Fee 5% × 210,000 = 10,500; prior applied fee 4,000 -> 6,500 if invoiced. Eligible reversal 10,000 -> fee delta -500. |
| FIN06 | Three certificates 100,000 / 150,000 / 50,000 incremental gross; advance 60,000, retention 15,000, current dues 225,000; final settlement total 300,000. |
| FIN07 | Partial payment 50,000 of certificate 1 leaves 25,000; with certificate 2 new 112,500 -> 137,500 currently payable. Prior certificate and paid amount remain separate. |
| FIN08 | Retention release in two parts, cap and duplicate retries; no added work value. Advance recovery capped at remaining balance; zero-net certificate not misclassified as canceled. |
| FIN09 | Stored material 20,000 certified, then installed; reclassify, no duplicate certified value. Independently handle actual stock and cost. |
| FIN10 | 160 m3 concrete delivery vs independent 147.5 m3 certified labor; no inferred waste or automatic match. Return stock and valuation correction trace to original cost. |
| FIN11 | Budget 300,000; actual 100,000, open commitment 120,000, ETC excluding 50,000 or inclusive 170,000 -> EAC 270,000 either way. |
| FIN12 | Late site expense, closed period, missing receipt, unsupported owner-paid settlement; authorized capture preserved, no incorrect posting. Normal complete transactions finalize without approval chain. |
| FIN13 | Import active job: opening advance, retention, AP/AR, prior certified/billed/paid, stock and custody reconcile to owner balances; no fake historical invoices or duplicate cash. |
| FIN14 | Negative certificate correction after partial payment: explain source, linked commercial/financial correction, reconcile remaining advance, holdback and applied amount without destructive edit. |
| FIN15 | Two tenants, two legal entities, restricted site clerk, withheld cost visibility, external party without user account; all backend direct endpoints fail closed when unauthorized. |
| FIN16 | Company owner directly records complete routine expenses and certified documents without fabricated approvals; larger company optional approvals use current policy, no new mandatory chain. |


### C.4 Construction operational acceptance U01–U22

| ID | Task / test | Expected observable evidence |
|---|---|---|
| U01 | Small owner logs complete 1,500 expense from custody 10,000 | Single focused action where authorized; balance 8,500; no fabricated approvals; source link; retry no duplicate. |
| U02 | Same expense personally paid | Reimbursement exposure shown, no company cash decrease at capture; settlement no second cost. |
| U03 | Concrete arrives without PO, 160 m3; labor claim 147.5 m3 | Separate entry and measurement, no inferred difference/waste, truthful pending/receipt state and owner resolution. |
| U04 | Existing supplier bill settled from custody | Select existing liability; no second expense; if unavailable in current code, implementation gap, never false paid state. |
| U05 | Owner payment 250,000 to company's account allocated 50,000 + 180,000 | One receipt, 20,000 unallocated; project view and cash reconcile; concurrent excess rejected. |
| U06 | Owner directly pays external party | No fictitious company treasury movement; correct classification per approved financial policy, visible unresolved if unknown. |
| U07 | Crew/equipment daily rows using previous day template | Context only, new actual quantities/date explicit; paste errors located; no copied payment or evidence. |
| U08 | Small subcontract without portal | Clerk records already agreed contract and paper certificate; no tender, login or approval imposed without genuine policy. |
| U09 | General contractor splits BOQ across self and two subs | Independent units/terms; overlap/remaining clearly indicated; no duplicated commitments. |
| U10 | Quantity and fixed-price lines, cumulative and current entry | Mode explicit, correct prior values from source, delta preview matches owner; no fake physical qty for fixed price. |
| U11 | Three certificates in FIN06 and partial payment FIN07 | Recover 60,000 advance, 15,000 retention, 225,000 current dues; partial outstanding visible, no payment/claim confusion. |
| U12 | Extra work or negative certificate correction | Actual event retained; correction reason/source; immutable earlier certificate, no automatic upstream approval. |
| U13 | Closed period / missing document | Actual date preserved; user sees exact block and next permitted task; no silently shifted posting date. |
| U14 | Uncertain network after submit | No duplicate effect; pending confirmation distinct from saved; retry identical key retrieves authoritative result. |
| U15 | Switch site/entity while form open, revoke permission | Warn/discard or securely resume allowed draft; no leak or wrong site save; direct API unauthorized rejects. |
| U16 | Portfolio and statement review | All categories included, no editable totals, source drilldown, as-of/stale/pending visible, role restriction respected. |
| U17 | Imported BOQ and active site workbook containing #REF!/external link | Preview errors, no silent zero, valid mapping and reconciled openings, retry safe. |
| U18 | Physically complete site with retained funds unpaid | Operational close distinct from financial obligations; report outstanding release without forced writeoff. |
| U19 | Narrow receipt-only or custody-only permission | Authorized task reachable via nav/search, no unrelated parent permission required; denied actions hidden and backend rejects. |
| U20 | Arabic RTL phone and keyboard-only desktop | Correct focus, direction, labels, currency, line input, recovery; no page overflow or inaccessible controls. |
| U21 | Six UI states plus actual business statuses | Loading/empty/error/no permission/partial/stale truthful and actionable; no false zeros or success; accessible text. |
| U22 | Larger company configured genuine approval vs small direct flow | Both supported with same owner operation and data; no mandatory workflow engine or fake approval event. |


### C.5 Construction UX01–UX19

| ID / task | What user supplies or selects | Result / canonical owner | Exception / alternate path |
|---|---|---|---|
| UX01 بدء مشروع قائم أو جديد | Name, customer if needed, site, start date, known contract, template optional | Projects creation; Construction contract when applicable | Existing job opens migration workflow; no obligatory bid. |
| UX02 عرض سعر / مناقصة | Scope/BOQ, estimated resources, rates, revisions | Sales quotation + Construction estimate boundary | Losing bid never posts costs or commitments solely because quoted. |
| UX03 تسجيل عقد | Party, project, signed source/date, scope and basis, terms | Construction commercial record; Sales/Projects source links | Minimal actual awarded contract path, optional import; no invented signature. |
| UX04 إسناد أعمال لمقاول | Work scope/zone/quantity, contractor, rate/basis, responsibility | Construction allocation + Purchasing commitment | Split/overlap warning; permitted variation, no duplicate PO. |
| UX05 استلام خامات | Supplier, note/date, actual items/qty/unit/location, link PO if available | Inventory receipt / Purchasing receipt linkage | No PO -> use permitted direct path or save receipt observation; no fake PO or price. |
| UX06 صرف/رد/نقل خامات | Item, qty, site/from/to, purpose, custody responsibility | Inventory issue/return/transfer | Insufficient stock -> existing scoped override only when allowed, otherwise preserve report and resolve; no fictitious receipt. |
| UX07 تسجيل مصروف | Category, amount, date, payer, evidence as required | Expenses, Payments or supported purchasing flow | Split payment, missing receipt, duplicate warning, period issue; no double expense. |
| UX08 استلام/توزيع دفعة | Actual payer, recipient/account, amount, date, refs, allocation | Payments/Subledger, project funding projection | Unallocated remainder; direct owner-paid external case separate, no treasury effect. |
| UX09 عهدة وتسوية | Employee, amount/source/date or referenced expense/bill, return | Expenses advance/application + Payments | Existing supplier bill settlement not new cost; missing supported capability -> resolution. |
| UX10 تسجيل شراء نقدي | Supplier, goods/service, receipt/use, payer and amounts | Relevant Purchasing/Inventory/Invoicing/Expenses/Payments commands | One form may produce linked owner documents; no second entry, no false atomic success. |
| UX11 عمالة ومعدات | Work area, crew/equipment, hours/day/quantity, agreed rate where authorized | Construction activity/Projects time/cost sources | Own employee vs external crew vs hired equipment; avoid duplicate payroll/expense. |
| UX12 أعمال منفذة | Date, work item, zone, performed qty, executor, evidence | Construction measurement, project progress view | Extra work not yet agreed is visible but not automatically billable; rejection/remeasurement. |
| UX13 مستخلص عميل | Contract, period, prior/now values, external certification if any, adjustments | Construction commercial certificate; Projects billing eligibility and Invoicing | Claim distinct from certified value; supported direct already-certified path; correction links. |
| UX14 مستخلص مقاول باطن | Downstream contract, claimed vs accepted quantities, deductions, evidence | Construction certificate + Purchasing/AP and Invoicing integration | No login required for subcontractor; partial dispute preserved; no automatic upstream certification. |
| UX15 تسجيل سداد/تحصيل | Select due item or real advance, amount/date/account, allocation | Payments/Subledger | Partial/multi-item allocations, overpayment/unapplied, external settlement path distinct. |
| UX16 تعديل أو تصحيح | Source record, correction type/date/reason and difference | Actual source owner correction/reversal | No editing posted facts; closed period handled by finance; preserve original occurrence. |
| UX17 كشف حساب موقع/مقاول | Date range, site/contract/party, optional posted/pending views | Composed read model; sources own figures | No manually editable summary; pending, stale and inaccessible amounts labeled. |
| UX18 إنهاء وتسليم مشروع | Completion facts, outstanding work, documents | Projects/Construction close with finance obligations linked | Physically complete with unpaid retention allowed; no forced settlement/write-off. |
| UX19 نقل أعمال قائمة من Excel | File, column mapping, cutover, validated opening facts | Existing owner import and opening reconciliation | Reject unresolved duplicates and formula/link errors, no fake historic transaction replay. |


### C.6 Real Estate original 136 scenarios

Each original acceptance row is preserved directly from its originating research file rather than reconstructed from a summary. All NOT RUN. RE03 F03 and F04 are separate fixtures. Appendix C maps each ID to implementation gaps.

### RE01 — `TODIR_REAL_ESTATE_DEVELOPMENT_FIELD_REALITY_AND_UX_RESEARCH_01.md`

| ID | Parent / tasks | Given → action → expected evidence |
|---|---|---|
| RE-A01 | R01 / UX01–02 | Import mixed villas, apartments and commercial spaces with duplicate code and unknown area basis → preview → valid stable identities; invalid rows explained, no duplicate unit or fake inventory SKU. |
| RE-A02 | R01, R03 / UX02–04 | Two authorized agents from different branches reserve one unit concurrently → one wins; other gets understandable conflict, no disclosure of buyer and no double effective rights. |
| RE-A03 | R03 / UX04 | Hold expires simultaneously with confirmation → one transactional outcome; paid/disputed booking not silently released by timer; retry same result. |
| RE-A04 | R02 / UX03 | Compare cash and installment offers with distinct fee components → totals and schedule reconcile; neither offer creates hold or receipt. |
| RE-A05 | R02, R04 / UX03–05 | Change list price after signed sale → old signed snapshot unchanged; authorized amendment has separate history. |
| RE-A06 | R03–05 / UX04–06 | 20,000 deposit converts into 240,000 down payment plan → existing receipt linked once, remaining 220,000, unit total 1,200,000. |
| RE-A07 | R04 / UX05 | Enter previously signed direct sale without fake lead/quote → authorized activation if eligible; otherwise preserve evidence and explain actual blocker. |
| RE-A08 | R04 / UX05 | Conflicting historic signed paper → capture dispute only; no second effective contract or fabricated unit. |
| RE-A09 | R05 / UX06,08,16 | First issued installment 80,000, receipt 50,000 → 30,000 open under fixture 5.1; correct future schedule and cash, no double counting. |
| RE-A10 | R05 / UX06 | Receipt 100,000 across two permitted contracts → 90,000 applied, 10,000 unallocated and one cash movement, as fixture 5.5. |
| RE-A11 | R05 / UX07–08 | Record post-dated cheque, present, return, replace and clear → correct owner states and affected obligation reversal; no false cleared cash or duplicate receipt. |
| RE-A12 | R05 / UX06 | Save response lost after payment owner commits → recover original payment identity and correct allocation; no second posting; show truthful pending until confirmed. |
| RE-A13 | R05–06 / UX09 | Reschedule only future 880,000 → eight 110,000 rows; earlier 30,000 open and prior applied payment unchanged; immutable history. |
| RE-A14 | R06 / UX10 | Paid reservation 20,000, lawful fee 2,000, refund 18,000 → refund payable until actually paid; unit release per approved policy; correct cash reconciliation. |
| RE-A15 | R06 / UX11 | Swap unit or change buyer under approved policy → atomically validate rights, preserve old contract/settlements, no double effective sale; if gate unresolved, explicit unsupported action. |
| RE-A16 | R07 / UX12 | Two brokers claim buyer → preserve attribution conflict; resolve under rule; no double entitlement; staged commission example 5.3. |
| RE-A17 | R07 / UX12 | Paid commission and contract cancellation → calculate policy-authorized recovery, owner settlement reference and unchanged history, not fictitious money movement. |
| RE-A18 | R08 / UX13 | Outsourced project with Construction disabled → supplier costs through existing owners, no mandatory specialized subcontract module or duplicate cost. |
| RE-A19 | R08 / UX13 | Mixed self-execution and outsource, shared pool 900,000 + direct 130,000 → allocated costs 350,000 and 680,000; correction deltas reconcile; no double aggregate. |
| RE-A20 | R09 / UX14–15 | Unit ready, contract permits possession before final installments → handover with future balance; evidence, separate clearance, no automatic recognition; support linked. |
| RE-A21 | R09 / UX14 | Keys actually delivered before clearance recorded → factual capture, visible unresolved clearance, no false approval or title claim. |
| RE-A22 | R10 / UX17 | Import partially paid existing contract with historical aggregate and outstanding cheque → reconcile opening balances, preserve evidence/unknowns, retry no duplication or recreated historical receipt. |
| RE-A23 | R10 / UX16,18 | Portfolio across sold/available units and changed schedules → scoped totals reconcile to contract, cash and financial owners; partial/stale data labeled, no zero substitution. |
| RE-A24 | All | Restricted salesperson/collector switches legal entity → no unauthorized cached data, direct route/API fail closed, authorized narrow task discoverable. |
| RE-A25 | All | Same company policy-free routine receipt vs configured controlled exception → ordinary authorized direct path; real exception routes to owner; no fake approval or blanket queue. |
| RE-A26 | All | RTL mobile reserve/search and desktop schedule paste, keyboard, errors, unsaved recovery → governed components, no re-entry, no mixed list/create collision; human targets evaluated separately. |
| RE-A27 | R01–06, R08–09 | Missing legal/finance policy or disabled owner module → permitted internal preparation/evidence only; controlled reason and resolution, no fake license/journal or unsupported country activation. |
| RE-A28 | All | Entitled but inactive, read-only/wind-down and active scopes → existing lifecycle and permissions enforced; retained historical reads as allowed; no duplicate activation data. |

### RE02 — `TODIR_REAL_ESTATE_DEVELOPMENT_UNIT_INVENTORY_SALES_CONTRACTS_AND_CUSTOMER_LIFECYCLE_RESEARCH_02.md`

| ID | Parent | Given → action → expected |
|---|---|---|
| RE2-A01 | R01/A01 | Villa without floor + apartment + land parcel → create/import → stable unique rights, no artificial hierarchy or SKU |
| RE2-A02 | R01/A02 | Building and included apartment overlap → two concurrent reserve attempts → one valid exclusive claim, loser safe message |
| RE2-A03 | R01/A01 | Unreleased unit entered internally → attempt marketing/booking action → blocked when required, specific release reason; no invented permit |
| RE2-A04 | R01/A05 | Sold apartment remeasured → capture survey → signed original area unchanged, explicit amendment needed |
| RE2-A05 | R01/A02 | Bundle apartment and garage; garage separately held → reserve bundle → no partial claim or release |
| RE2-A06 | R02/A04 | P1 mixed plan vs cash alternative → compare → 1.2m price, 60k extra fee separated, conditional 180k displayed, no hold or payment |
| RE2-A07 | R02/A05 | Change price list after offer/signature → current signed values unchanged; expired offer visibly refreshes through authority |
| RE2-A08 | R02/A04 | 100k divided across 3 rows → generate → exact sum with disclosed residual; repeated preview deterministic |
| RE2-A09 | R03/A06 | 20k actual cleared preallocation deposit → link EOI then allocate/convert → same receipt, remaining 220k down, no duplicate funds |
| RE2-A10 | R03/A02–03 | two branches concurrently reserve same right, expiry race → single winner, version/clock proof and no buyer leak |
| RE2-A11 | R03/A03 | paid/disputed booking reaches expiry → task and reason, no automatic release/refund |
| RE2-A12 | R03/A06 | channel says paid, no proof of recipient → capture external report, no company cash/confirmed settlement |
| RE2-A13 | R04/A07 | signed direct sale with verified prerequisites → record/activate without fake lead or quote; original signature date retained |
| RE2-A14 | R04/A08 | conflicting signed paper contract → capture restricted dispute; no second effective sale or overwrite |
| RE2-A15 | R04/A05 | co-buyers with payer different from both → preserve roles and signed shares; no implied debt split |
| RE2-A16 | R05/A09–10 | P2 partial collection and split receipt → owner result 30k due, future 880k; one 100k payment allocated 90k, 10k unallocated |
| RE2-A17 | R05/A11 | cheque received then returned/replaced → no false cleared cash, all instrument links remain; finance effect RE03 gate |
| RE2-A18 | R06/A13 | P2 reschedule future 880k into 8×110k → earlier cash and open 30k unchanged, old future rows visible |
| RE2-A19 | R06/A13 | attempt change used/cheque-linked row → safe amendment preview, no regenerate/delete; owner resolution required |
| RE2-A20 | R06/A13 | early settlement proposal 20k concession → proposed 890k remaining including earlier 30k; no actual receipt created |
| RE2-A21 | R06/A15 | P3 buyer transfer with 350k private payment → preserve 900k remaining, no developer cash from private consideration; legal/finance gate |
| RE2-A22 | R06/A15 | P4 swap, B lost to another buyer before effect → original A stays effective; no partial rights transfer or duplicate receipt |
| RE2-A23 | R06/A14 | P5 lawful refund 18k paid 10k → outstanding refund 8k, release determined separately; no automatic default fee |
| RE2-A24 | R06/A15 | cancelled A subsequently resold → attempt reinstatement → conflict, no overwrite, legal resolution |
| RE2-A25 | R07/A16–17 | P6 two competing brokers, then split under valid rule → 24k max total; staged eligibility; reversal separate from actual cash |
| RE2-A26 | R09/A20–21 | P7 ready/delivered with future 300k → delivery evidence, no false full settlement or revenue; support linked |
| RE2-A27 | R10/A22 | import historic contract with only aggregate receipts, outstanding cheque, duplicate external key → preview/reconcile, no recreated history |
| RE2-A28 | R10/A23 | historical buyer transfer + swap + cancelled resale → current sales count one effective right; statements reconcile to original source |
| RE2-A29 | All/A24–28 | narrow employee, entity switch, missing owner module, blocked country policy → direct authorized task discoverable, no stale unauthorized data or fabricated effect |
| RE2-A30 | All/A25–26 | routine sale/receipt without optional approval vs genuine authority conflict, mobile search + desktop plan grid → direct path, safe blocked effect and draft preserved; human usability timed separately |
| RE2-A31 | All/A12 | commit succeeds, response lost during booking or finance handoff → stable request retry returns original result; no duplicate sale/receipt |
| RE2-A32 | R08/A18–19 | developer outsourcing with Construction inactive → sale and readiness evidence via permitted owners; no forced Construction or double project cost; accounting detail deferred RE03 |

### RE03 — `TODIR_REAL_ESTATE_DEVELOPMENT_FINANCIAL_OPERATIONS_COLLECTIONS_AND_DEVELOPMENT_COSTING_RESEARCH_03.md`

| ID | Trace | Acceptance and oracle |
|---|---|---|
| RE3-A01 | R03–05, RE-A06, RE2-A09, F01 | Existing 20k booking converts once into 240k down; 220k remainder, 1.2m price. Replay creates no second receipt/contract allocation. |
| RE3-A02 | R05, RE-A09, RE2-A16, F01 | Collect 50k on issued 80k, 290k cumulative paid, 30k open and 880k future under stated accounting policy; no fabricated AR or forced full receivable. |
| RE3-A03 | R04–05, F02 | Separate 60k maintenance component; 10k paid against it leaves 50k, unit price paid 290k unchanged, actual gross receipts 300k. |
| RE3-A04 | R05, RE-A10, F03 | A30k/B80k due; one 100k receipt, allocations 30k/60k; A zero/B20k, 10k unapplied. Payment/GL once. |
| RE3-A05 | R05, RE2-A16, F04 | Separate RE02 variant A/B80k eligible; allocate 50k/40k, remaining 30k/40k and unapplied 10k. Reject over-application on RE01 variant. |
| RE3-A06 | R03–05, F05 | Unallocated verified 80k receipt later assigned 60k, 20k remains; no fake contract, no new cash. |
| RE3-A07 | R05, F06 | Provider 100k, fee2k, payout98k reconciles; replay webhook or statement match no extra receipt. Verify status before cash availability. |
| RE3-A08 | R05, RE-A12, F07–08 | Wrong allocation corrected with cash unchanged; lost response/duplicate proof lookup finds existing payment, retry application only. |
| RE3-A09 | R05, RE-A24 | Concurrent receipt allocation requests, differing payload under same key; only eligible source/target amounts applied; conflict or original result, scoped errors. |
| RE3-A10 | R05, RE2-A15 | Actual payer different from buyer; store distinct roles, approved treatment or restricted observation; no cross-party ordinary apply. |
| RE3-A11 | R03–05, RE2-A12 | Broker says paid without proof; no settled amount/company cash. Later verified legal receipt and remittance use correct owner path, not second collection. |
| RE3-A12 | R05, RE-A11, F09 | 80k dated cheque received, returned before clearance, replacement clears once; instrument lineage, no false cash and correct debt. |
| RE3-A13 | R05, F10 | Under approved provisional policy reverse only actual prior provisional application; actual bank reversal when bank had credited; no duplicate restored receivable. |
| RE3-A14 | R05, F11 | Batch 20/40/60k, first/third cleared ->80k; 40k remains pending/returned according to evidence; one deposit vs instrument-level matching. |
| RE3-A15 | R05, F12 | Outgoing 50k cheque return/replacement; payable remains/restores per owner, actual bank debit once on replacement. |
| RE3-A16 | R05–06, RE-A13, RE2-A18–19 | Future 880k→8×110k; prior 30k open/290k paid unchanged, reject silent amendment of paid/instrument-linked rows. |
| RE3-A17 | R06, RE2-A20 | 20k early-settlement concession -> proposed 890k remaining including 30k current; no cash until actual receipt, credit/finance policy verified. |
| RE3-A18 | R06, RE-A15, RE2-A21 | Buyer A→B, private 350k not developer cash; 900k claim preserved or approved transferred, old payer history intact. |
| RE3-A19 | R06, RE2-A22 | Swap old 1.2m/new1.5m, carry300k once; new outstanding1.2m; concurrent target conflict preserves original contract. |
| RE3-A20 | R06, RE-A14, RE2-A23 | Paid booking20k, lawful approved deduction2k, refund18k; first10k payout ->8k remaining; no auto-release/fee. |
| RE3-A21 | R06, R09 | Signed contract paid300k, authorized refund250k across dates; after100k paid,150k outstanding; legal fee/refund/correction/possession tracked separately. |
| RE3-A22 | R07, RE-A16, RE2-A25, F13 | 24k total commission, first12k at signing, second after360k cleared; splits7.2/4.8k first,14.4/9.6k total; no cheque-based false trigger. |
| RE3-A23 | R07, RE-A17, F14 | Paid12k, legally valid clawback, recover5k ->7k remains; no phantom cash or automatic duplicate payout. |
| RE3-A24 | R04–05, F15 | Maintenance60k held,10k remitted ->50k held; independent from price and restricted cash; policy missing blocks financial effect. |
| RE3-A25 | R08, RE-A18, F19 | Outsourced project, Construction inactive; vendor service cost120k, paid100k, AP20k; cost120k once, no fake internal work. |
| RE3-A26 | R08, RE-A19, F16 | Shared900k+direct130k→unit350k/680k; -90k correction ->320k/620k, total940k. Source/project/unit reconciliation and immutable lineage. |
| RE3-A27 | R08, F17–18 | Rounding residual conserved; distinct area/count drivers sum to pool, frozen denominator/eligibility; no duplicate pool allocation. |
| RE3-A28 | R08, F20 | 1m actual+1.2m open+0.5m uncommitted ETC=2.7m; inclusive ETC1.7m also2.7m; cash and posted cost distinct. |
| RE3-A29 | R08, F21–22 | Missing denominator/source shows unallocated/unavailable, no false zero. Sold-unit source correction governed by period and policy, not blanket redistribution. |
| RE3-A30 | R08 | Stock purchase/issue/credit/payment and certified work/accrual/bill linked; count authoritative incurred cost once, preserve correction and commitment actualization. |
| RE3-A31 | R08/R10, F23–25 | Cash baseline2m,15m obligations,13m no-inflow gap; approved forecast scenarios reconcile; restricted/undrawn excluded, no cash duplication with cheques. |
| RE3-A32 | R05/R10, F26 | Assigned1m nominal,850k finance proceeds,100k direct transferee payment -> no extra company cash, legal settlement once; collect-as-agent/remit path leaves no free cash. No unauthorized modification of transferred right. |
| RE3-A33 | R09, RE-A20–21 | Delivered unit with future300k remains collectible; actual possession before recorded clearance visible; no automatic revenue/title/fully paid status. |
| RE3-A34 | R10, RE-A22, F27 | Historic aggregate290k and opening AR30k under fixture, outstanding future cheque; no recreated transactions, import replay/correction safe; owner control totals reconcile. |
| RE3-A35 | All, RE-A23–28 | Role, tenant, legal entity and project/customer scopes, narrow discoverability, direct URL/API denial, active vs read-only/wind-down, RTL/LTR keyboard and mobile; no stale previous entity data. |
| RE3-A36 | All, RE-A25–27 | Policy-free authorized direct operation; configured exceptional approval only, blocked/unavailable owner, incomplete proof; true saved/pending/failed/posted labels; resume known payment without reentry. |
| RE3-A37 | R05/R08/R10 | Accountant-signed alternative recognition/invoice policies, finance component and commission/cost classification; balanced journal, source IDs, period/FX, AR/control, reporting reconciled; no duplicate effects. |
| RE3-A38 | R10 | Reports/exports by as-of and scoped entity reconcile to sources; actual zero vs unavailable distinct; no summing contract balance plus same AR or project pool plus unit allocation; late event and versioned statement checked. |

### RE04 — `TODIR_REAL_ESTATE_DEVELOPMENT_OPERATIONAL_UX_DESIGN_RESEARCH_04.md`

| ID | Task / scenario | Observable acceptance and invariant |
|---|---|---|
| RE4-U01 | UX01 import mixed unit types and overlapping right | Preview row reasons, stable identities, counts; no artificial floor/SKU, no auto release; duplicate rejected |
| RE4-U02 | UX02 mobile available search and accessible list | Find correct unit by budget/area/code, no unneeded fields, board/list same scope, inspector preserves filters |
| RE4-U03 | UX02/04 competing branches + expiry/bundle | two real sessions, one effective right; paid/disputed expiry not auto release; safe conflict without buyer disclosure |
| RE4-U04 | UX03 prepared cash and mixed plan comparison | exact server totals, additional60k distinct, conditional due and residual; no hold/payment; expired price preview refresh |
| RE4-U05 | UX04a preallocation deposit/broker reported | no fake unit, actual receipt linked once; unverified report not cash |
| RE4-U06 | UX04b convert actual20k booking | 240k down less20k =220k; no re-enter customer or duplicate receipt |
| RE4-U07 | UX05 direct signed paper with no quote | valid authorized activation or truthful blocked evidence, original date; no fabricated lead/order/invoice |
| RE4-U08 | UX05 co-buyers/different payer/conflicting paper | distinguish roles, signed history and restricted dispute; no duplicate effective contract or assumed debt split |
| RE4-U09 | UX06 partial receipt F01 | one receipt, 290k paid, 30k open, 880k future per fixture; correct date and owner record |
| RE4-U10 | UX06 multi-contract F03/F04 | separate fixtures, one100k receipt and90k applied/10k unapplied; no cross-party apply, row caps and owner readback |
| RE4-U11 | UX06 lost response / partial allocation / retry | simulate timeout after commit, show original receipt ID, retry only unfinished owner effect; no duplicate cash |
| RE4-U12 | UX06 third-party payer, unknown transfer, provider fee | actual payer/beneficiary distinct; evidence-only until confirmed; 100k gross/98k net/2k fee under fixture |
| RE4-U13 | UX07a office batch 20 rows and one cheque multi-installment | paste, keyboard, row errors, reference checks, no repeated modals; no generated receipt or false cleared cash |
| RE4-U14 | UX07b return/replace incoming and outgoing | show original/replacement, actual prior settlement reversal only; clear once; no automatic status based on due date |
| RE4-U15 | UX07b partial batch presentation/reconciliation | 20/40/60k first/third cleared80k; remaining40k not cleared; owner bank match/source line once |
| RE4-U16 | UX08 worklist narrow collector | commercial due vs AR/coverage distinct, direct receive from row, no wrong recipient reminder, permission scope proof |
| RE4-U17 | UX09a future schedule change | 880k→8×110k, paid290k and 30k open intact, before/after snapshot, used/cheque-linked rows protected |
| RE4-U18 | UX09b early settlement | proposed concession20k/remaining890k, no new receipt; correct authorized policy/evidence |
| RE4-U19 | UX10 refund partial and separate unit release | 18k refund obligation, 10k paid/8k outstanding, no default fee, release only when policy; resale conflict |
| RE4-U20 | UX11a transfer buyer | 350k private transaction not company cash; 900k outstanding preserved/approved transfer, former customer data/notice scope safe |
| RE4-U21 | UX11b swap | 1.2m→1.5m, carry300k once, remaining1.2m; concurrent target loss keeps original right |
| RE4-U22 | UX12 broker attribution/split and recovery | competing attribution no double entitlement; staged24k max, 12k recovery/5k actual/7k remain, permission restrictions |
| RE4-U23 | UX13a outsourced project without Construction | cost120k once, paid100k AP20k, no forced construction/internal receipt; correct source trace |
| RE4-U24 | UX13b allocations and correction | 350k/680k then320k/620k total940k, residual exact; missing driver/source not zero, historical version stays |
| RE4-U25 | UX13a/b actual/commitment/EAC and recognition gates | 2.7m EAC correct in both ETC forms; no duplicate cost from purchase/issue/payment; approved owner vectors required |
| RE4-U26 | UX13c forecast and assigned rights | 13m gap under fixture; restricted/undrawn excluded; 850k proceeds no duplicate100k transferee cash |
| RE4-U27 | UX14 delivery with future installments or late evidence | 300k future unchanged, actual possession visible even incomplete clearance, no automatic revenue/title |
| RE4-U28 | UX15 support from unit | existing owner case, minimal permitted context and preserved navigation; no duplicate case or warranty claim |
| RE4-U29 | UX16 statement/print across versions and maintenance | actual gross vs price paid, issued AR vs future, pending instrument; drill-down/print reconciled, unknown not zero |
| RE4-U30 | UX17 opening import replay | historic aggregate290k/open AR30k and outstanding instrument, no recreated historical cash; source key replay and reconciliation |
| RE4-U31 | UX18 portfolio/resale and cross-module partial | effective right counts, actual/forecast/source coverage; no double summing schedule/AR or allocations/source; restricted drill-down |
| RE4-U32 | All: product simplicity / context | single known company/branch/party no selector/re-entry, each R/C field reason, no technical IDs, one obvious action, no mixed forms |
| RE4-U33 | All: optional approval vs legal gate | direct eligible routine; genuine configured exception and missing owner precise result; no fake approval/pending queue |
| RE4-U34 | All: auth/lifecycle/tenant switch | narrow route discoverability, direct URL/API reject, cache/draft scope isolated, entitlement separate, historical reads permitted |
| RE4-U35 | All: six states / network / stale | skeleton, real empty, error/retry, no permission, partial, stale; lost connection, unsent vs committed; no data loss or false success |
| RE4-U36 | All: RTL/LTR/keyboard/responsive and evidence | actual browser both languages, inspect final 390px and desktop; screen reader/focus, i18n semantic parity, no raw codes |
| RE4-U37 | All: approved finance corrections, period/FX/tax | owner journal/open-item/instrument/period vectors signed and verified; no invented posting; unmet gate blocks dependent action |
| RE4-U38 | All: pilot time and spreadsheet independence | observed unassisted normal/exception tasks; no unsupported operational Excel step, record time/errors/assists and owner truth; targets not achieved until measured |


### C.7 Real Estate technical DP-01–DP-16

| ID | New technical design proof (planned) | Owner |
|---|---|---|
| DP-01 | Concurrent whole building vs child and bundle vs independent garage, two branches: lock all conflict atoms, one winner, zero partial rights, loser privacy | sector PostgreSQL |
| DP-02 | Concurrent expiry/confirm/paid dispute; database clock and same locked command, exact replay, no paid auto-release | sector |
| DP-03 | Attempt duplicate exclusive interest in another development/seller without authority verification; release blocked, no second right; valid independent partner right only after evidence | sector/legal |
| DP-04 | Direct signed evidence with missing finance policy, actual state and specific blocker; no fake AR/GL; positive approved effect once | sector/Invoicing/Ledger |
| DP-05 | Confirm stale pricing/obligation version after changed terms or receipt, recover unsaved inputs and re-preview; no silent rewrite | sector + owner |
| DP-06 | Multi-line payment 50 targets accepted where eligible; invalid 51 or unsupported sub-batch handled explicitly, one receipt; lost response after each owner step no duplicate | Payments/Subledger |
| DP-07 | Source identity/provenance/DDL migration permits approved real estate only; wrong source/direction/permission denied; existing Sales/Purchasing/POS/Projects/Service/direct remain valid | Invoicing |
| DP-08 | Cheque batch with duplicate, wrong currency, mixed valid rows; custody/clearance/replacement and bank-import collision; no paper treated as bank cash, only original effects reversed | Payments/Banking |
| DP-09 | Assignment/swap with target race, unauthorized old-buyer access and concurrent partial refund; one effective right, capped payout, owner refs conserved | sector/finance/Support |
| DP-10 | Allocation driver changes after preview; source correction and sold-unit period close; explicit new delta and unallocated, total matches original sources | Projects/Accounting/sector |
| DP-11 | Restricted collection/assigned right overlaps, partial remittance, forecast dedupe, source coverage incomplete; no unrestricted cash inflation | Banking/Planning/sector |
| DP-12 | Construction off with property workflow; Construction on consumes same generic payment/cheque/cost owner; no fork/duplicate dependency; existing non-industry tenant unchanged | Platform/owners |
| DP-13 | Opening import interrupted after owner accepted row; retry identical key restores result, changed payload rejected, unknown historical facts not fabricated | sector + owners |
| DP-14 | Permission-scope switch, direct URL, narrow role, stale response, module wind-down, old buyer, attachments and export; no unauthorized fields | Platform/owner/UI |
| DP-15 | RTL/LTR mobile and keyboard, six UI states + business outcome distinctions; separate ListPage/form, zero duplicate entry and no raw IDs; inspect actual screenshots after final code | frontend |
| DP-16 | Actual API/PostgreSQL failure and retry of composite command, source event replay/out-of-order correction, independent work remains recoverable; no frontend saga | integration |


### C.8 Real Estate task catalogue (24)

| Task | Arabic / English | Actor / form | Ownership and classification | RE02 |
|---|---|---|---|---|
| RE-UX01 | إعداد المشروع والوحدات / Set up development | setup; WizardPage bulk/dedicated form | sector + Projects/Directory, N/R | T01 |
| RE-UX02 | الوحدات المتاحة / Find available unit | sales; ListPage + inspector | sector N | T02 |
| RE-UX03 | عرض سعر / Prepare and compare offer | sales; DocumentPage | sector/pricing, N/E | T03 |
| RE-UX04a | طلب حجز دون تخصيص / Register interest | sales; focused Dialog | CRM/sector/Payments, R/N/E | T04 |
| RE-UX04b | حجز وحدة / Reserve unit | sales; focused Dialog | sector N | T05 |
| RE-UX05 | تسجيل عقد بيع / Record signed contract | contracts; DocumentPage | sector + owner billing integration N/E/G | T06 |
| RE-UX06 | استلام دفعة / Receive and allocate | collector; existing owner form | Payments/Subledger E/R/G | T07 |
| RE-UX07a | تسجيل مجموعة شيكات / Batch instruments | treasury; DocumentPage | Payments E/G | T07 |
| RE-UX07b | إيداع ومتابعة الشيكات / Present, clear, return, replace | treasury; owner list/detail & focused actions | Payments/Banking E/R/G | T07 |
| RE-UX08 | متابعة المستحقات / Collections worklist | collector; ListPage | sector read + owners N/E/R | T07,T15 |
| RE-UX09a | إعادة جدولة / Reschedule | contract; DocumentPage | sector + finance E/N/G | T08 |
| RE-UX09b | تسوية مبكرة / Early settlement | contract/finance; focused document | sector + finance E/N/G | T09 |
| RE-UX10 | إلغاء واسترداد / Cancel and refund | contract/finance; document | sector + Payments/Subledger/Invoicing N/E/G | T12 |
| RE-UX11a | تنازل عن التعاقد / Buyer assignment | contract; dedicated document | sector + finance N/E/G | T10 |
| RE-UX11b | استبدال الوحدة / Swap unit | contract; dedicated document | sector + finance N/E/G | T11 |
| RE-UX12 | عمولات الوسطاء / Attribution and commission | sales/finance; list + owner action | CRM/sector/AP/Payroll/Payments N/E/G | T13 |
| RE-UX13a | تسجيل تكلفة تطوير / Record development cost | site/accounts; existing owner actions | Projects, Purchasing, Expenses, Inventory, Invoicing R/E | — |
| RE-UX13b | توزيع تكلفة / Allocate development costs | accountant; DocumentPage | sector allocation projection + Projects/Accounting N/E/G | — |
| RE-UX13c | توقع السيولة / Cash forecast & assigned rights | treasury/manager; existing forecast, focused evidence | Banking/Planning + sector references R/E/G | — |
| RE-UX14 | تسليم الوحدة / Handover | delivery; document | sector N/G + Projects | T14 |
| RE-UX15 | متابعة ما بعد البيع / After-sales | support; existing owner routes | Support/Service R/E | T14 |
| RE-UX16 | كشف حساب التعاقد / Contract statement | collector/finance; read-only | sector projection + all finance owners N/E | T15 |
| RE-UX17 | استيراد العقود القائمة / Opening migration | setup/accounts; WizardPage | sector + owner opening capabilities N/E/G | T16 |
| RE-UX18 | متابعة المشروعات / Portfolio | management; dashboard + links | sector projection / Projects/Planning/Banking N/R/E | T15 |


### C.9 Foundation IFX01–IFX12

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


### C.10 Foundation IFA01–IFA38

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


### C.11 Foundation FUX01–FUX12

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


## Appendix D. Computed dependency check

Computation uses the exact 24-row Foundation §4.2 inspected subset; it is complete for the selected root sets because each transitive edge is represented, but not the entire repository registry. The new modules are absent at current pin and excluded from the count; after registration the applicable sector root must be added and validated. No runtime graph or commercial entitlement has been changed. The graph has no cycle within these 24 rows. Root closure, sorted set and paid prerequisites below are **under current manifests**, not a proposed package grant. Banking and Accounting are full operational requirements; Support is explicitly included for R09, resolving the earlier illustrative RE financial-only closure which omitted it.


| Root set | Existing module count | Transitive closure | Purchasable prerequisites |
|---|---:|---|---|
| Construction direct roots | 15 | catalog, directory, expenses, finbase, hr, inventory, invoicing, ledger, payments, platform-kernel, pricing, projects, purchasing, subledger, tax | hr, projects |
| Construction full roots | 19 | accounting, banking, catalog, directory, expenses, finbase, hr, inventory, invoicing, ledger, payments, payroll, platform-kernel, pos, pricing, projects, purchasing, subledger, tax | accounting, hr, payroll, pos, projects |
| RE direct roots | 2 | directory, platform-kernel |  |
| RE full roots including Support | 21 | accounting, banking, catalog, crm, directory, expenses, finbase, hr, inventory, invoicing, ledger, payments, payroll, platform-kernel, pos, pricing, projects, purchasing, subledger, support, tax | accounting, hr, payroll, pos, projects, support |
| Mixed full roots | 21 | accounting, banking, catalog, crm, directory, expenses, finbase, hr, inventory, invoicing, ledger, payments, payroll, platform-kernel, pos, pricing, projects, purchasing, subledger, support, tax | accounting, hr, payroll, pos, projects, support |


Retain these requirements until X01 proves a safe owner dependency change. Even if optionalization is technically proven, a mandatory business workflow may still require the provider. No dependency closure calculation is proof of active entitlement or go-live. A general ERP tenant with no activity profile is unaffected.


## Appendix E. Canonical documentation amendment queue

Use the exact repository paths at the current pin; no modifications have been made. Each affected owner gets a single amendment only for its approved gap. Do not replace existing packs or change unrelated requirements. Before X08 closes, name actual final paths, record accepted changes and owner contract identifiers, not just references to this queue.


| Current canonical pack path | Review / amend only if required by approved scope |
|---|---|
| `docs/modules/04_ERP_SAAS_DIRECTORY_PARTY_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Directory party/roles and verified identity (SF01/05/11) |
| `docs/modules/05_ERP_SAAS_CATALOG_PRODUCT_UOM_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Catalog UOM references, no property SKU (SF01/06) |
| `docs/modules/06_ERP_SAAS_FINBASE_CURRENCY_PAYMENT_TERMS_MONEY_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | FinBase money/FX/payment-term/rounding snapshot (SF03/07/13) |
| `docs/modules/07_ERP_SAAS_PRICING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Pricing reusable definitions without overriding sector signed offer (SF07) |
| `docs/modules/08_ERP_SAAS_TAX_ENGINE_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Tax country and effective-dated document policy (SF07/13) |
| `docs/modules/09_ERP_SAAS_LEDGER_POSTING_ENGINE_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Ledger approved semantic facts, clearing and corrections (SF02–08/13) |
| `docs/modules/10_ERP_SAAS_SUBLEDGER_OPEN_ITEMS_SETTLEMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Subledger application, controlled nonordinary effects and source/opening linkage (SF02–05/07/12) |
| `docs/modules/11_ERP_SAAS_INVOICING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Invoicing trusted source mapping, certified/partial billing, approved schedule and corrections (SF07) |
| `docs/modules/12_ERP_SAAS_PAYMENTS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Payments receipt recovery, actual instruments, multi-target UX and authorized payer/recipient (SF02–05) |
| `docs/modules/13_ERP_SAAS_INVENTORY_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Inventory owned/nonowned custody, actual valuation and returns (SF06) |
| `docs/modules/14_ERP_SAAS_SALES_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Sales optional quote/context; no alternative property sale source (SF01/07) |
| `docs/modules/15_ERP_SAAS_PURCHASING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Purchasing certified service source and commitment actualization, no fake receipt (SF06/07) |
| `docs/modules/16_ERP_SAAS_ACCOUNTING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Accounting recognition/cost classification/close and control reconciliation (SF08/13) |
| `docs/modules/17_ERP_SAAS_HR_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | HR actual employee scope and optional provider review (SF02/09) |
| `docs/modules/18_ERP_SAAS_PAYROLL_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Payroll actual source and dependency review (SF09) |
| `docs/modules/19_ERP_SAAS_CRM_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | CRM party/lead/opportunity link and referral, no duplicate pipeline (SF01/11) |
| `docs/modules/20_ERP_SAAS_POS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | POS Banking dependency and ordinary regression only (FG07) |
| `docs/modules/21_ERP_SAAS_EXPENSES_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Expenses direct eligible expense, custody, stable advance issue and existing AP (SF02) |
| `docs/modules/22_ERP_SAAS_FIXED_ASSETS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Fixed Assets actual owned asset cost source only (SF09) |
| `docs/modules/23_ERP_SAAS_PROJECTS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Projects source facts, contract/customer billing, commitment and forecast (SF01/07/08) |
| `docs/modules/24_ERP_SAAS_SERVICE_MAINTENANCE_FIELD_SERVICE_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Service authorized work-order and equipment source only (SF09/11) |
| `docs/modules/25_ERP_SAAS_BANKING_CASH_MANAGEMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Banking instrument evidence, scoped treasury/forecast, dependency graph (SF04/05/10) |
| `docs/modules/28_ERP_SAAS_BUDGETING_FINANCIAL_PLANNING_FPA_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Planning forecast/budget source integration as required (SF08/10) |
| `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Helpdesk/Support property handover link, access/after-sales (SF11) |
| `docs/modules/30_ERP_SAAS_SUBSCRIPTIONS_RECURRING_BILLING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` | Subscriptions: preserve explicit tenant business vs platform SaaS boundary; no new implementation by implication (FG08) |


Platform governance paths: `docs/adr/module-manifest-registry.md`, `docs/adr/entitlement-activation.md`, `docs/adr/module-lifecycle.md`, `docs/adr/module-schema-boundaries.md`, `docs/platform/modules.md`, `docs/platform/entitlements.md`, `docs/platform/module-lifecycle.md`, `docs/platform/module-manifest-schema.json`, `docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md`, `docs/engineering/enterprise-operational-excellence/NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md`. Review existing exact governing decision; update only if an approved change is necessary. Keep current Analysis governance and applicable skill/owner docs if analytical work is authorized. Do not create a third product, new generic approval engine or new commercial billing system. Final sector numbers and Foundation/Freeze location chosen at canonical adoption after collision check.


## Appendix F. Documentary verification and final disposition

Performed in this delivery: primary file path/byte hash identification; exact predecessor row extraction; expected count, uniqueness and sequential ID assertions; transitive dependency graph cycle and closure computation for the inspected subset; independent Decimal arithmetic for contract, certificate, custody, allocation, EAC and receipt fixtures. All these documentary assertions passed. No executable product test, build, migration, actual DB/API/Playwright, official legal/accounting sign-off or human acceptance was performed. Code review was selective at the named pin, not a full implementation-readiness audit. No repository modifications. The proposed designs are selected, not formally adopted. All X01–X10 design closure items remain open; actual release gates remain NOT RUN. **Next action: authorize a single bounded closure mission F0 against §8 and Appendix E, obtaining missing specialist/customer evidence; do not issue an unrestricted coding prompt yet.** The document is complete as a reconciliation and readiness register; full implementation freeze is NOT COMPLETE. No new research phase is recommended.

