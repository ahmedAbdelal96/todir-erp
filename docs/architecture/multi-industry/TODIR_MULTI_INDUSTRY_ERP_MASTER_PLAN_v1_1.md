# TODIR — Multi-Industry ERP Product Strategy & Architecture Master Plan

**Version:** 1.1 — Proposed strategic and architecture baseline; contractor operating-model clarification  
**Date:** 2026-12-13  
**Phase 1 only:** Construction & Real Estate Development  
**Repository:** `ahmedAbdelal96/todir-erp`, `dev`  
**Reviewed baseline:** `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`  
**Status:** MASTER PLAN DRAFT — not an implementation authorization or production certification.

## 0. Executive decision

TODIR shall remain one modular, multi-tenant ERP product and one codebase. Sector specialization shall be composed from existing horizontal modules, small versioned industry profiles, and genuinely specialized business modules. The first sector expansion is strictly limited to Construction and Real Estate Development. Other verticals, a marketplace and a general-purpose customization engine are not part of this phase. Existing retail, trade, manufacturing and service capabilities remain supported; this plan does not reopen their scope.

Build the smallest industry-composition capability that serves these two verticals. Start with Construction because project cost control and certified work are reusable by developers undertaking construction. Proceed to Real Estate Development without forcing developer customers to purchase or activate Construction if they outsource construction and need only ordinary procurement/project controls. This is an implementation sequencing recommendation, not a claim of market demand or a calendar commitment.

The commercial offering may use `TODIR Construction` and `TODIR Real Estate Development`; these are packages, not separate installations, products with separate code, or new security systems. Customers can operate multiple activities and activate both packages where entitled. One legal entity may use both; multiple legal entities remain distinct accounting and security scopes. No silent intercompany posting or automatic consolidation.

## 1. Evidence, decision and scope discipline

- **LOCKED:** existing architectural decisions cited in section 12, including one codebase, single writer, module ownership, acyclic hard dependencies, RLS, immutable posted financial and stock facts, explicit entitlements and activation.
- **PROPOSED:** new vertical boundaries, industry-profile composition, sequencing and release scope below; subject to canonical Module Pack reconciliation and Product Owner approval.
- **OBSERVED:** source files and manifests reviewed at the baseline; a method or declared capability is not proof of an end-to-end production journey.
- **VALIDATE:** accounting, legal, market or contract policies that require actual customer samples, finance-owner sign-off or official country sources. Do not fill missing decisions with guesses.
- **DEFERRED:** not authorized in phase 1; do not implement merely because an interface may later need it.

The document complements, not replaces, the approved master architecture and Module 23 Projects Pack. The detailed phase-1 Module Packs must become the canonical WHAT/WHY, while AGENTS.md and the applicable skills govern HOW. Reconcile names and document numbering with the existing register before committing. No repo files were changed for this draft.

## 2. Product positioning and customer eligibility

### 2.1 Construction

Primary pilot hypothesis: small and mid-sized general contractors, specialty subcontractors and fit-out/MEP/civil contractors that manage multiple projects/sites, customer contracts, BOQs, procurement, site material consumption, labor, periodic progress certificates and subcontractor payments. Prioritize conventional measured-quantity and fixed-price contracts with documented terms. Avoid first pilots whose mandatory operation depends on advanced EPC claims, bespoke public tender portals, highly regulated infrastructure controls or full BIM/CPM scheduling.

Economic buyer: owner/general manager or finance director. Champions: project manager, commercial manager/QS, accountant and procurement manager. Core tasks: estimate profitable work, approve scope, know remaining cost and commitments, certify work, bill accurately, collect, pay subcontractors and close the contract with a defensible history.

### 2.2 Real Estate Development

Primary pilot hypothesis: small and mid-sized residential or mixed-use developers selling identifiable units in their own projects, using bookings, signed contracts, structured installments, brokers, construction cost tracking and handover. A developer may outsource the works or have its own construction operations. Do not conflate developers with brokerage-only businesses, property managers, hotels, facility managers or mortgage lenders.

Economic buyer: owner/CEO or CFO; champions: sales director, collections manager, development manager and project accountant. Core tasks: prevent duplicate unit sale, convert bookings to contracts, manage installments and adjustments, see collections and expected cash, track cost and margin, hand over units and manage post-sale service.

### 2.3 Commercial validation before pilot

Use Egypt as the initial discovery hypothesis (not an approved launch-country decision). Interview at least a small representative cohort of contractor and developer organizations separately; acquire anonymized artifacts: BOQ, estimate, signed contract, change order, two successive progress certificates, subcontract statement, retention release, property unit register, reservation, contract, installment schedule, cancellation and handover. Include finance and daily users. Confirm must-have workflows, frequency, alternatives, switching friction and willingness to pay. Do not manufacture market size or customer commitments. Release country, tax/accounting rules and pricing remain unapproved. Keep the existing general ERP roadmap independent of the sector rollout.

## 3. Competitor findings and product implications

| Source | Observed market pattern | TODIR implication |
|---|---|---|
| Odoo construction industry and milestone invoicing | Industry workflows extend Sales, Purchase, Inventory, Projects and Invoicing; progress and variation control | Compose existing apps, don't build another ERP |
| Daftra construction documentation | BOQ and estimates flow into quotes/contracts; certificates, advances, reversals and retention release | Arabic-market contractor MVP needs a complete contract-to-cash workflow, not a task tracker |
| Microsoft Dynamics Project Operations | Progress billing and retention are contract-controlled | Separate measurement, certified entitlement and financial documents |
| Oracle Primavera Unifier | Vendor commitments, payment applications, accumulated values, stored materials and retention | Subcontract certification is distinct from ordinary goods receiving; stored-material billing needs explicit policy |
| SAP Real Estate Development Lifecycle Management | Project, cost/contract and property-sales lifecycle integration | Separate unit-sale domain from project execution/cost domain |
| Egyptian Hunt ERP and Double Click | Units, installments, brokers, collections and property operations | Local developer usability depends on the whole booking-to-handover lifecycle |
| IFRS Foundation | Real estate revenue timing depends on contract and applicable criteria; inventory cost is governed separately | Never equate reservation, invoice, certificate, payment, physical progress or handover with revenue recognition automatically |

These are public product/documentation observations, not source-code audits of competitors or proof of feature parity. Detailed source URLs are in section 13.

## 4. Current TODIR reuse and gap matrix

| Capability | Canonical owner today | Evidence and phase-1 action |
|---|---|---|
| Tenant, legal entity, branch, identity, permissions, entitlements | Platform | Existing kernel and signed snapshot; reuse. Verify provisioning and subscription-control-plane workflow; do not assume commercial automation exists. |
| Module go-live, read-only/wind-down | Platform | Existing lifecycle contract; reuse. Industry profile application must call it, not bypass it. |
| Task navigation | Frontend/platform | Existing permission-driven task destinations; industry profile may prioritize and recommend, not hide authorized tasks or grant access. |
| Parties, customers, suppliers, brokers | Directory | Reuse party identity; sector owns only specialized relationship/contract facts. |
| Product/UOM/material definitions, pricing | Catalog/Pricing | Reuse material and service identity; contract prices are frozen snapshots. Physical real-estate units are not ordinary stock SKUs. |
| CRM and ordinary quotations | CRM/Sales | Reuse lead and opportunity lifecycle; map accepted quote where supported. No duplicate CRM or independent generic quotation engine. |
| Project/WBS, schedules, labor, budgets and forecasts | Projects | ProjectService methods, owned entities and Module 23 documented; reuse. |
| Project cost facts and commitments | Projects | Source-owned purchases, material issues, expenses, labor and invoice/correction integration documented; verify cost mapping and deduplication in sector journeys. |
| Commercial construction terms, measured quantities and certificates | New Construction candidate | Module 23 §§685–687 explicitly defers specialized progress certificates, retention and advanced subcontracting. Add only genuinely missing domain. |
| Procurement and commercial subcontract commitment | Purchasing | Owns PO/commitment, approval and supplier invoice source. Keep this ownership; add typed certified-work handoff rather than fake warehouse receipts. |
| Site stores and material usage | Inventory | Existing transfers, issue, receipt, reservations, valuation; link site/project/task via owner capabilities. No duplicate inventory. |
| Fixed assets, service, support, HR, payroll, expenses | Existing modules | Reuse equipment, maintenance, warranty/support, workforce and expenses. Statutory payroll is not a phase-1 promise. |
| Legal invoices and payment schedules | Invoicing/FinBase | Existing source-draft contract, immutable invoices, terms, corrections. Contractual installments remain distinct until financial issuance rules apply. |
| Receivables, advances, settlements, cash | Subledger/Payments/Banking | Reuse authoritative money movement, allocation and statement facts. Verify special deposit/retention/conditional rights; no parallel ledger. |
| Journal, closing, accounting, tax | Ledger/Accounting/Tax | Own all journals/financial reporting and tax. Reconcile recognition and cost policy; no hard-coded country or account IDs in verticals. |
| Land, development hierarchy, unit identity, booking and sale contract | New RealEstateDevelopment candidate | No separate sector owner in baseline module directory; specialized aggregate is required, with Projects linkage. |
| Unit cost allocation and recognition | Sector facts + accounting owners | Gap: reproducible land/common-cost allocation, inventory/cost-of-sale and revenue-recognition policy. Cannot substitute FixedAssets or generic project margin. |
| Commercial subscription automation | Platform/control plane | Entitlement snapshot exists; complete billing/onboarding readiness not established. Module 30 is tenant-business recurring contracts, not TODIR's own SaaS billing. |

Evidence classification: implementation presence and selected repository acceptance records reviewed; no fresh build, runtime or customer-scale certification performed. Validate all provider contracts before authorizing implementation.

## 5. Architecture: minimum shared sector foundation

### 5.1 Layering and composition

```
Industry profiles (configuration / packaging / setup)
       Construction                  RealEstateDevelopment
       |        \                       /       |
       +--------- Shared business capabilities -+
          Projects, Directory, CRM, Sales, Purchasing,
          Inventory, Invoicing, Payments, Subledger, Ledger,
          Accounting, Tax, Expenses, Service, FixedAssets, HR
                         Platform Kernel
```

Diagram is conceptual, not a final hard-dependency graph. Keep profiles declarative; no domain business logic inside onboarding. Do not add reverse dependencies from horizontal modules to either vertical. Horizontal modules expose explicit owner capabilities/events and consume approved generic facts only. RealEstateDevelopment may optionally consume Construction capabilities for developer-owned projects; Construction must not depend on RealEstateDevelopment. Both link to Projects; neither creates another generic project/WBS/cost ledger.

Proposed initial profile IDs: `construction`, `real-estate-development` plus unchanged default/general behavior. Profiles are not business modules by themselves. Versioned manifests declare labels, recommended/required/optional module sets, dependencies, role template suggestions, setup steps, dashboards/shortcuts, document templates and approved seed/config references. Implement as minimal code-backed registry or existing supported configuration first; avoid generic low-code tooling, dynamic script execution and new entitlement engine. Select final persistence/registration design after inspecting current setup routes and module registry.

### 5.2 Onboarding contract

1. Select one or both business activities per authorized legal entity; optional profile changes are auditable.
2. Preview actual dependency closure from manifests, entitlement differences and setup prerequisites; don't silently activate or upsell.
3. Establish company, currency, tax country, branches, required financial setup and authorized roles. Existing entities and historical records are preserved.
4. Apply versioned template idempotently via existing owners, with dry-run/diff, explicit confirmation for consequential changes and resumable checkpoints.
5. Perform module activation and go-live in existing lifecycle order; activation failure leaves a recoverable partial state, not a false success.
6. Show role-relevant navigation and pending work; existing authorized destinations remain discoverable. No new security role engine, no UI-only restriction.
7. Package removal is not data deletion; use wind-down/read-only rules, block unsafe removal of required capabilities and preserve historical access.

Entitlement = commercial grant; activation = operational readiness; permission = who may act; record scope = which tenant/entity/project/unit; profile = defaults and prioritization. Keep all distinct. Use existing `EntitlementSnapshot`, guard and capability resolution. Do not assume features/limits enforcement or automatic subscription sale is complete merely because those fields exist.

### 5.3 Data, transactions and integration laws

Single writer per aggregate; no direct inter-module table joins/writes or cross-schema FKs that violate project policy. Typed immutable source references include tenant/legal entity, document/line/revision, amount/currency, effective date and idempotency identity. Cross-owner operations use transaction coordinator where compatible or durable outbox/inbox with explicit Pending/Confirmed/Failed/Unknown states, owner-status query and recovery. Retry must never generate duplicate invoices, receipts, commissions or cost facts. Enforce optimistic versions or locks where contention can oversell units or overcertify quantities. Tenant, legal entity, project and resource permissions are tested on the actual backend, including exports and deep links.

## 6. Construction — proposed first vertical MVP

### 6.1 Actors and flow

Estimator/QS creates bid estimate and hierarchical BOQ → commercial manager approves quotation → customer acceptance/contract activation → project manager establishes WBS/site/cost mapping → procurement and warehouse record commitments and actual cost → site engineer/QS measures executed quantities → authorized reviewer certifies → finance issues legal invoice/settles advances/retention → treasury collects → final certificate and defect/retention release → contract close. Subcontractor certification and payment are a parallel vendor flow linked to the same project and PO/commitment.

### 6.2 Essential deliverables

| ID | Capability | Ownership and acceptance intent |
|---|---|---|
| C01 | Tender, hierarchical BOQ and reusable work-item analysis | Construction owns bid work items, estimate revisions, rates/material/labor/equipment assumptions. Catalog/Directory identity reused; standard quotes via Sales owner where viable. |
| C02 | Contract/version/approved variations | Construction owns construction terms and contractual quantities/rates; link Projects and existing change-order/budget owner. Approved commercial changes cannot silently rewrite certified work. |
| C03 | Site execution/cost control | Projects owns WBS, actuals, commitments and forecast. Map BOQ/cost codes to work nodes, sites/stores and source lines; support allocation without duplicating cost. |
| C04 | Customer measurements and progress certificates | Record measurement evidence, cumulative previous/current quantities and values, approved period, approvals and invoice eligibility. Distinguish submitted, certified, billed, collected. |
| C05 | Subcontractor certificates | Purchasing retains PO/commitment; Construction owns certified service quantity/terms and references. Approved vendor certificate maps to owner AP draft; no fake material receipt. |
| C06 | Advances, retention, approved deductions and releases | Construction calculates entitlement under frozen contract policy; finance owners post/apply/reverse. Dedicated commercial schedule is not AR/AP balance. |
| C07 | Corrections, claims/variation register and closure | Reversal/adjustment documents, dispute states, authorized quantity override or approved variation, final measurement, unresolved amounts and retention release. Complex claims adjudication deferred. |
| C08 | Project commercial dashboard and documents | Original/current contract, actual cost/commitments, forecast, measured/certified/billed/collected amounts, pending approvals, retention and advance balance; each traced to owner fact. |
| C09 | Opening migration | Import active contracts, BOQ baseline, prior approved/billed measurements, retention/advance opening and link financial opening facts; never reissue historic invoices. |

### 6.3 Financial and lifecycle invariants

- Distinguish BOQ quantity from stock quantity and progress from cost percentage. Measure by approved unit/contract-line version. Contract total = approved base + approved variations, not tender estimate. No overcertification without an approved scoped policy/variation; no overlapping duplicate certificate for same quantity. Version concurrent certificate approval against the same certified baseline.
- Proposed certificate lifecycle: Draft → Submitted → Certified or Rejected; Certified → financial handoff Pending → Linked/Failed; payment state read from finance. Correct certified history with linked adjustment/reversal, never overwrite. Distinguish cancellation of draft, approved reversal and invoice credit/debit correction. Reconcile cumulative quantity and monetary balance after reversal.
- Advance request, received/paid advance, recovery and balance are distinct. Retention withheld, eligible for release, released and paid are distinct; accounting decides conditional/unconditional right and correct posting. Neither is an arbitrary discount. Tax basis and statutory deductions require effective-dated launch-country approval.
- Illustrative deterministic pre-tax fixture: current certified gross 200,000 EGP; contract explicitly specifies retention 5% and advance recovery 10% on that gross; retention 10,000, recovery 20,000, net amount before other approved adjustments/tax 170,000. If remaining recoverable advance is 12,000, recovery is capped at 12,000 and net is 178,000 under the fixture policy. This is not a statutory rule or journal instruction. Release of retention must not duplicate underlying revenue or cash. Financial owner signs the actual invoice/journal/settlement oracle.
- Prevent double count of materials issued versus supplier invoice cost, and of subcontract commitment versus actual AP cost. Use Projects source identities and authoritative cost fact/reversal semantics. Reconcile committed, actual and forecast separately. Reporting gross margin is not a statement of recognized revenue unless tied to Accounting.

### 6.4 UX and MVP boundaries

Workspaces: tender/estimate, contracts and BOQ, site measurement, customer certificates, subcontract certificates, advance/retention tracking, contract 360 and portfolio. Keep list/view separate from create/edit. Spreadsheet-like controlled BOQ entry/import, row validation, units, revision comparison, preview totals, print/export and Arabic/English terms. Engineer sees technical quantities; finance sees amounts and financial actions according to permissions; manager sees approvals. Use existing My Work/notification capabilities when verified. No requirement for external Primavera integration, BIM, advanced claims engine, automated equipment telemetry or general-purpose schedule planner in phase 1. Provide basic document/evidence attachments through platform.

### 6.5 Contractor operating-model requirements — Product Owner clarification

The first Construction release must support specialty contractors (earthworks, foundations, structural, MEP, finishing and similar trades), general contractors and companies acting in both roles on different contracts. A customer's business must remain operable when every counterparty uses paper, Excel, email or its own software. Neither an external user account nor a TODIR subscription is a prerequisite to any essential contract, measurement, certification, payment or closeout journey. External collaboration/portal and cross-tenant exchange are optional future enhancements, not phase-1 dependencies. A party reference is not an identity account; use Directory, with explicit internal entry permissions, actual source/actor, attachments and recorded external approval evidence. Never impersonate an external approver or infer consent from a local entry. If counterparties both subscribe, their ledgers, contracts and approvals remain isolated; no automatic cross-tenant writes.

- **Flexible scope:** start from tender, direct award, signed contract or active-job opening; support one specialty package, many packages, multiple contracts per project where applicable, and mixed self-performance and subcontracting. Do not mandate the full tender or owner-project lifecycle for a specialist. Work-package taxonomy, sites, WBS/cost-code mapping and units are configurable. An awarded subcontract may cover a whole package, a fraction of a BOQ line, several lines, or a separately measured operation; do not assume a one-to-one client/subcontract line or identical rates/units. Use explicit scope/coverage mapping; detect duplicate or conflicting allocations while allowing distinct operations on the same physical work. Keep internal execution separate from billable measurement.
- **Contract modes:** measured unit-price, fixed-price/lump-sum with milestones or approved progress, labor-only, supply-and-install, equipment/time-based. Each signed contract has its own pricing, quantity evidence, materials responsibility, advance/recovery, retention/release, deductions, payment conditions and approvals. Terms are versioned and not copied implicitly from the customer contract. Daily labor/equipment records may support certification and cost, but do not create a second payroll or asset engine. Detailed pack must verify cost source and owner integration for each mode.
- **Materials and equipment:** support subcontractor-supplied inputs; company-supplied free-issue inputs for project consumption; company-supplied chargeable inputs under signed terms; custody/return of unused material where applicable. Separate physical issue, custody, actual consumption, chargeback and supplier settlement. No automatic charge to subcontractor or double counting of project material cost; finance/stock owners determine posting for each case. Reuse Inventory, Purchasing, Expenses, Projects, Fixed Assets and Service as appropriate; avoid fabricated goods receipt for measured work. Equipment can be owned or hired; distinguish hours/days, approved usage, rental commitment and actual cost.
- **Independent downstream and upstream certification:** keep site measurements, internally accepted work, customer/consultant certification, subcontract certification, billing and cash separate. A subcontract may be payable before the owner certifies or pays; any conditional payment rule is contract-specific and subject to legal review. Track disputes, partial acceptance, rework, excess quantities, material on site if contract permits, approved variation and retention release without silently changing earlier certificates. The detailed pack shall specify stage transitions and permitted corrections with an independent financial oracle.
- **Site usability:** allow Excel/BOQ import and printable/exportable contracts and certificates, simple mobile-friendly daily site records and attachments; internal recording of externally signed documents with dates/references and source provenance. A small contractor can use minimal steps and roles without an enterprise approval hierarchy; larger firms can separate QS, site engineer, project manager, purchasing and finance. Reuse existing access and approval services; never bypass financial or quantity controls. No mandatory portal, BIM, GPS, device integration or new generic workflow engine.

Illustrative validation case: an owner awards 1,000 m³ excavation at EGP 200/m³. The company allocates 400 m³ to self-performance and 600 m³ to two external contractors (350 at EGP 130/m³ and 250 at EGP 145/m³). Both subcontractors have no TODIR accounts. They may submit independent paper measurements. If one performs 200 m³ and the other 100 m³, their pre-tax gross certified amounts are EGP 26,000 and EGP 14,500. If the company self-performs 100 m³, actual measured progress totals 400 m³; the owner may independently certify only 350 m³ (EGP 70,000 gross). These figures are not interchangeable; track unapproved work and actual project costs, and do not infer profit or cash from gross certificates. Detailed design must extend this fixture with a second cumulative certificate, materials responsibility, independent retention/advance recovery, correction and final reconciliation.

## 7. Real Estate Development — proposed second vertical MVP

### 7.1 Actors and flow

Development manager defines project/phases/land/buildings/units → sales manager approves unit prices and payment plans → CRM agent qualifies lead → authorized salesperson reserves an available unit with expiry and deposit policy → contract approval/signing → installments become due under the signed schedule → finance collects and applies funds → authorized modifications/cancellation/transfer when applicable → construction readiness and handover → service/support. Developer tracks project procurement and execution through Projects and optional Construction; the latter is not mandatory for the sales workflow.

### 7.2 Essential deliverables

| ID | Capability | Ownership and acceptance intent |
|---|---|---|
| R01 | Development hierarchy/unit register | Sector owns land/phase/building/floor/unit commercial identity, area/attributes, availability and handover state; link generic Project IDs. Do not sell units via Inventory quantity decrement. |
| R02 | Unit price and payment-plan versions | Effective dates, approvals, unit price snapshot, fixed/percentage installments, dates, residual rounding and explicitly priced fees. Reuse pricing/money definitions if suitable; no global price mutation of signed contracts. |
| R03 | CRM-to-reservation | Reuse CRM/Directory; authorized hold, reservation expiry/extension, deposit requirement, release and atomic exclusivity; ensure exactly one active reservation/sale per unit. |
| R04 | Sale contract lifecycle | Parties, co-buyers if approved, terms snapshot, sign/activate, installment plan, contract documents, authorized changes; reservation is not legal sale or invoice. |
| R05 | Installments and collection | Contractual schedule vs issued invoice vs open item vs received/allocated amount; partial/late/early payment and approved reschedule with traceability. Payments/Subledger own real balances. |
| R06 | Cancellation and refund | Approved eligibility, contract version, computed refund/fees under policy, finance owner reversal/credit/refund, release of unit only at defined safe state. Basic assignment/transfer only if legal and operational policy confirmed before build. |
| R07 | Broker commissions | Directory broker identity; sector agreement, attribution, eligibility trigger, approval, reversal/clawback; AP/Payments own payable settlement. |
| R08 | Development cost and unit profitability | Projects owns cost facts. Approved versioned land/common/direct cost allocation, financial classification and cost-of-sale owner integration; reconcile to source and financial accounts. |
| R09 | Handover and post-sale | Readiness, contractual clearance, handover checklist/attachments/defects and link to existing Support/Service; handover not automatically revenue recognition. |
| R10 | Opening migration and portfolio | Import units, current reservations/contracts, historical schedules/collections and owner opening balances without recreating historic finance; inventory availability, sales funnel, collections aging, cash schedule, unit/project cost/margin with clear as-of time. |

### 7.3 Financial and lifecycle invariants

- Unit availability, legal contract, billing, collection and handover are separate dimensions. Block double reservation and double sale in the database/owner transaction, including simultaneous requests, expiry vs confirmation and retries. Historical reservations remain traceable. Do not use a frontend-only lock.
- Price and schedule freeze at signing; revisions preserve prior version and affected allocations. Illustrative fixture: 1,200,000 EGP contract, 240,000 down payment + 12 monthly installments of 80,000 = 1,200,000 total. Collecting 50,000 against an already issued 80,000 installment leaves 30,000 open in the finance owner; future contractual installments are not automatically outstanding AR. No duplicate posting on reschedule; distinguish forecast cash from receivable aging.
- Deposits may have different legal/financial character depending on contract. Never assume deposit is revenue, all installments are taxable invoices at signature, or collecting money establishes revenue. Refund/cancellation may require legal/finance approval and reversal; ownership remains unavailable until approved release criteria satisfied. Correct linked facts without deleting history.
- Unit cost allocation must be deterministic, versioned and reconcile to the accepted pool. Example only: shared cost pool 900,000; eligible units 100 and 200 area units; area policy gives 300,000 and 600,000. Direct costs allocated once, historical sold-unit treatment and later cost adjustment require an accounting policy. Do not treat property held for ordinary sale as a fixed asset merely because it is a building; do not post COGS using an unapproved allocation. IFRS 15 point-in-time vs over-time depends on contract criteria; IAS 2 is relevant where applicable. Country accountant and legal review mandatory before production.
- Commission trigger (booking, signing, collection, handover or other approved condition), beneficiary, currency and cancellation/clawback must be versioned. No automatic payouts based on UI state.

### 7.4 UX and boundaries

Unit availability board with filters and accessible list view, unit 360, lead/reservation workspace, contract and schedule preview, collections work queue, broker ledger view sourced from owners, project cost/margin dashboard, handover checklist. Reserve action must give clear conflict feedback; users do not re-enter customer or unit details. Role-sensitive amounts, customer documents and exports. No rental/lease management, property-management service-charge engine, brokerage marketplace, mortgage lending, escrow banking integration or country-specific off-plan portal in MVP unless mandated for the chosen pilot; if mandatory, block that pilot or formally extend scope rather than claim support. No maps/3D plans needed for core operational proof.

## 8. Cross-sector finance and compliance decisions required before coding affected workflows

| Decision | Required owner/evidence | Safe interim boundary |
|---|---|---|
| Launch jurisdiction and target contract types | Product Owner + local legal/finance specialist, official law and actual samples | Egypt discovery only; no commercial compliance promise |
| Invoice vs certificate, tax bases, advances, retention, withholding | Finance/Tax/Invoicing owners; golden contract and correction cases | No generic journal or tax percentage assumptions |
| Contract asset/liability and revenue recognition | Accounting owner and qualified accountant; applicable standards and policy | Preserve facts, do not infer recognition from invoices or cash |
| Developer land/WIP/finished unit classification and cost allocation | Accounting owner; approved cost pool and period/correction rules | No duplicated project/financial cost or FixedAssets workaround |
| Reservation deposit, cancellation, assignment, installment acceleration | Local legal/finance sign-off and representative contract | Do not claim legally certified workflow |
| Regulatory documents, e-invoicing/e-receipt, escrow if required | Official authority and verified provider integration | No production launch without applicable readiness |
| Historical migration | Finance/operations acceptance and opening reconciliation | No fake backfill or destructive migration |

Critical gaps affect only their dependent work. Independent research and implementation can proceed when authorized. The agent must not turn a missing locked accounting/legal policy into an undocumented default, nor stop all unrelated work.

## 9. Roadmap and bounded implementation missions

| Mission | Scope and exit gate |
|---|---|
| M0 — Strategy approval | Adopt this plan, confirm launch hypotheses; preserve current core roadmap. No implementation. |
| M1 — Canonical design and validation | Read actual project/finance/platform contracts and manuals; sample real contracts; produce one complete Construction Pack and one Real Estate Development Pack with traceable decisions and acceptance. Reconcile module registry, dependency matrix and existing canonical docs. Draft minimal composition contract. No speculative build. |
| M2 — Minimal sector composition | Implement only required profile registry, dependency preview, idempotent onboarding and navigation defaults on existing guards/lifecycle. No sector-specific data logic, no generic studio. Existing tenant regression and mixed-activity test pass. |
| M3 — Construction end-to-end | C01–C09 including both customer and vendor flows, approved finance policies, migration, seed, UI, API, cross-owner reconciliation and runtime acceptance. Vertical slices internal; no premature completion. |
| M4 — Real Estate Development end-to-end | R01–R10, using foundation/Construction only where relevant, with certified finance policies, concurrency and financial correction evidence. |
| M5 — Controlled pilots and commercial go-live | Verify current release/staging/restore/security, launch-country compliance, customer import, actual use, reconciliation, training/support and commercially entitled provisioning. Separate pilot approval from engineering completion. |

M2–M4 are proposed sequencing; detailed design may decide a small profile registry should be delivered inside M3 rather than standalone if that is simpler. M1 is the next actionable mission after strategic approval. No parallel effort on unrelated verticals, no blanket refactoring of core modules, no forced reopening of already accepted core scope. Only source-proven integration gaps in the authorized chain are fixed. Commercial dependencies from unfinished core work must be identified, not silently assumed completed.

## 10. Acceptance, security and delivery economy

Minimum representative seeded tenants: a contractor with two jobs and scoped site users; a developer with multiple phases and units, a broker and collections staff; a mixed developer/contractor entity or tenant; existing general ERP tenant as regression. Use development/disposable DB only. Core migration checks and existing tests appropriate to change. Require real API and browser proof for critical journeys, not mock screenshots. Test small meaningful fixtures for financial truth and targeted concurrency; no arbitrary millions of rows or repeated full-suite runs when risk does not justify them. A capacity claim requires a separate realistic workload and environment, not invented limits.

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

The Module Packs must expand these into concrete preconditions, inputs, expected states, financial oracles, negative paths and evidence references. Coverage chain: requirement → owner rule → DB → backend/API → seed → frontend → automated test → real runtime proof → PASS/FAIL. Do not mark a missing required layer N/A without justification. Use project statuses COMPLETE / BLOCKED / INTERRUPTED / NOT COMPLETE, and distinguish product-owner sign-off from engineering proof.

## 11. Agent handoff — next mission, after approval

This is a DESIGN mission, not permission to implement production code. Start from current `origin/dev`; record exact SHA. Read root AGENTS.md, PRODUCT_ENGINEERING_PRINCIPLES.md, backend/frontend AGENTS and applicable architect skills before any repository change. Read full applicable canonical packs, including Projects, Purchasing, Inventory, Sales, Invoicing, Subledger, Payments, Ledger, Accounting, Tax, CRM and current platform/UX decisions. Check actual code, manifests, source contracts, API, seed and test evidence; preserve unrelated concurrent changes.

Deliver one canonical industry-composition design in the existing architecture docs and one full pack per genuinely new sector module; avoid parallel governance and duplicate copies of requirements. Reconcile approved dependency graph, ownership, navigation, integration APIs and finance decisions. For C01–C09 (including §6.5 operating models) and R01–R10, classify REUSE / EXTEND EXISTING OWNER / NEW SECTOR OWNER / DEFER / BLOCKED with precise paths and acceptance oracles. Draft realistic actor journeys and screen inventory, lifecycle/state transitions, source identities, failure/recovery, migration and permissions, MVP and explicit deferrals. Use documented competitor evidence and anonymized market samples; distinguish validated facts from assumptions. Seek Product Owner only for consequential product/legal/accounting decisions; resolve ordinary technical/UX choices independently within the approved architecture.

Do not write production code, alter business data, add migrations, deploy, or implement other verticals during M1. No performance stress campaign or full runtime suite needed for documentation-only work. For documentation edits, validate links, ownership consistency, dependency graph and coverage; report gaps without false implementation claims. Return a single complete design package and precise decision register; unresolved legal/finance or missing client artifacts are genuine dependencies, not invented proof. If implementation is later authorized, use M2–M5 boundaries and project execution rules with focused tests, checkpoint and verified source identity.

## 12. Repository evidence register

All links below pin the reviewed SHA rather than moving `dev`. Selected files reviewed directly; long packs examined for relevant boundaries, not a complete line-by-line audit.

- [Master architecture blueprint](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/architecture/01_ERP_SAAS_MASTER_MODULE_AND_DEPENDENCY_BLUEPRINT.md): §§1, 5, 8, 19, 27, 35; one codebase and customization levels.
- [Projects Pack](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/modules/23_ERP_SAAS_PROJECTS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md): §§61, 184–215, 245–252, 684–687 and final sector extension note (line ~9329).
- [Projects manifest](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/backend/Modules/Projects/module.manifest.json), [ProjectService](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/backend/Modules/Projects/Services/ProjectService.cs), [Projects backend checkpoint](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/engineering/PROJECTS_BACKEND_EXECUTION_STATE.md).
- [Entitlements code](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/backend/Core/Entitlements/Entitlements.cs), [entitlements policy](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/platform/entitlements.md), [module lifecycle](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/platform/module-lifecycle.md).
- [Navigation decision](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md).
- [Module implementations/manifests](https://github.com/ahmedAbdelal96/todir-erp/tree/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/backend/Modules): Sales, Inventory, Purchasing, Invoicing, Subledger, Payments and Projects ownership reviewed; no independent Construction or RealEstateDevelopment folder observed.
- [Deployment acceptance](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/docs/engineering/DEPLOYMENT_RELEASE_ACCEPTANCE.md): documented operational gates not fully closed; reconcile fresh evidence before pilot.
- [Governance](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/AGENTS.md), [Product Engineering Principles](https://github.com/ahmedAbdelal96/todir-erp/blob/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938/PRODUCT_ENGINEERING_PRINCIPLES.md).

## 13. Public research sources

Reviewed 2026-12-13. Product documentation describes observed functionality, not guaranteed implementation parity or legal certification for TODIR.

1. Odoo: [Construction developer industry module](https://apps.odoo.com/apps/modules/19.0/construction_developer), [Milestone invoicing](https://www.odoo.com/documentation/master/applications/sales/sales/invoicing/milestone.html).
2. Daftra: [Construction product](https://www.daftra.com/برنامج-إدارة-شركات-المقاولات/), [Contract lifecycle and retention](https://docs.daftra.com/user_manual/دليل-متابعة-عقد-المقاولات-من-الإصدار-حد/), [Progress certificate creation](https://docs.daftra.com/user_manual/دليل-شرح-كيفية-إنشاء-مستخلص-جديد/).
3. Microsoft: [Project contracts](https://learn.microsoft.com/en-us/dynamics365/project-operations/prod-pma/project-contracts), [Progress billing](https://learn.microsoft.com/en-us/dynamics365/project-operations/prod-pma/project-create-advanced-contracts-for-billing-based-progress).
4. Oracle: [Payment application business processes](https://docs.oracle.com/en/industries/construction-engineering/primavera-unifier/26/business-process/paymentapplicationbusinessprocesses-73319a.html).
5. SAP: [Real estate development lifecycle management](https://help.sap.com/docs/REAL_ESTATE_DEVELOPMENT_LIFECYCLE_MANAGEMENT_S4HANA/10d72174fe994f0e8e82a8ac7c4eb041/4510aca1cd0a4c47bd3a02e80ee7cc15.html), [Cost and sales lifecycle](https://help.sap.com/docs/r/ce927c1a3bf3469ba4c131a8056ce771/1812%20FP01/en-US).
6. Egypt-market examples: [Hunt ERP real estate](https://hunt-eg.com/en/industries/real-estate), [Double Click real estate](https://www.doubleclick.com.eg/en-us/Real-Estate). Vendor claims, not independent customer research.
7. IFRS Foundation: [IFRS 15 real estate agenda decision](https://www.ifrs.org/projects/completed-projects/2018/revenue-recognition-in-a-real-estate-contract/), [IAS 2](https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/). Applicability and local legal requirements must be confirmed, not assumed.

## 14. Explicit decision register and final status

- User direction: phase 1 vertical expansion is Construction and Real Estate Development only.
- Existing approved architecture retained: one codebase, modular monolith, owner boundaries, explicit capabilities and entitlements.
- Proposed for approval: Construction-first sequence; separate vertical owners; minimal industry profiles; MVP C01–C09/R01–R10; no unrelated vertical work; Egypt-first discovery hypothesis.
- Open: launch country and customer cohort, legal/accounting policies, concrete sample contracts, final module identifiers/numbering, exact provider dependency closure, technical composition implementation placement, SaaS commercial provisioning and release readiness.
- No production implementation authorized by this document. No runtime tests executed. No GitHub commit, branch or change made. A guessed DTO filename returned 404 during exploration and was not relied upon; actual ProjectService and manifest evidence used instead.
- Strategic draft is delivered; implementation-ready full Module Packs, customer research and financial/legal sign-off remain outstanding. No MODULE COMPLETE or production readiness claim.
