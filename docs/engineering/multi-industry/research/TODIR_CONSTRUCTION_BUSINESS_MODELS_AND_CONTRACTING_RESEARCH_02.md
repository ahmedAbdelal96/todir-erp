# TODIR Construction — Business Models, Contracting & Work Allocation Research

**Research 02 | 2026-12-13 | Research draft — not implementation authorization**

Parent: `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md`. Companion: `TODIR_CONSTRUCTION_FIELD_REALITY_AND_UX_RESEARCH_01.md`. Scope: Construction, with Real Estate Development as the second (and only other) initial vertical. Baseline: `ahmedAbdelal96/todir-erp`, commit `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`. This increment is a product decision input; consolidate it into the final canonical Construction pack rather than creating a second governance system. No code, migrations or production approvals authorized.

## 1. Product decision: direct operation by default

The Product Owner explicitly rejects bureaucratic mandatory approval chains. This clarification governs Research 01: capture/review/effect are conceptual distinctions, NOT three mandatory screens or three mandatory approvals. An authorized employee completing a valid routine action can save/finalize it in one task using canonical owner commands. Human approval is required only by a genuine contract, accounting/security rule, or configured organization policy. Technical certification by an external party is a factual contractual condition, not automatically an internal workflow. An authorized clerk can record an already certified paper document with evidence; the system must not pretend to obtain the external party's signature. Do not create a construction-only approvals engine. Exceptions require clear resolution and visibility, not a generic approval queue for every record. Mandatory authorization, integrity, audit, financial-period and tax controls cannot be switched off.

## 2. Evidence and its limitations

Research 01 records cell-level findings in the concrete/finishing contractor sample, including independent ready-mix deliveries and labor measurement (`191.xlsx`, `اعمال الخرسانات`), direct owner payments and split funding (`دفعات تحت الحساب`), office fees and formula gaps (`كشف حساب نهائي`), and cumulative certificates (`مستخلص الفطيم.xlsx`). These motivate the models below; they do not establish legal terms or representative prevalence in Egypt. This increment reopens Research 01 and the pinned source documents, not a full fresh recalculation of all workbooks. No interviews, actual signed contracts, competitor runtime trials or production tests were conducted. All numerical acceptance fixtures below are synthetic. Do not publish or commit private source workbooks or sensitive identifiers.

Documented benchmarks (accessed 2026-12-13): AIA distinguishes construction management as adviser from construction manager as constructor; the latter can use cost plus fee with or without a guaranteed ceiling [S1–S2]. Procore separates upstream prime contracts and downstream commitments, with change orders and external paper claim capture [S3–S5]. Nama documents contract-line work breakdown, cumulative measurements, certificates, and a path to enter a certificate directly rather than always require a prior measurement document [S6–S9]. RICS consultation guidance describes valuation against the applicable contract and inspection/measurement, including variation adjustments [S10]; it is not Egyptian law. These are evidence of domain patterns, not a recommendation to copy their entire workflows. Their internal architecture and usability performance have not been independently verified.

## 3. Model the business along independent axes

| Axis | Supported launch design candidates | Must not be inferred |
|---|---|---|
| Contract relationship | Upstream customer contract; downstream subcontract; adviser/management engagement; direct owner-contracted vendor | Fixed company-wide role; a supplier must be a subscriber |
| Scope | Excavation, concrete, foundations, MEP, finishes, infrastructure, equipment/crew services; reusable work categories | A different module or fixed database table per trade |
| Compensation basis | Unit rate; fixed amount; milestone/% of agreed value; time/day/equipment hour; reimbursable eligible cost plus fixed or percentage fee; mixed contract | All work is a stock sale or every paid amount is revenue |
| Resource responsibility | Own labor/material/equipment; labor only; supply and install; free-issued material; chargeable material; hired equipment | The same physical quantity always drives every party's billing |
| Contract administration | Direct record with valid authority; policy-configured internal checks; recorded external certification | Every document requires several approvals |
| Work delivery | In-house, externally assigned, split, successive packages, parallel contractors | All subcontract commitments are one-to-one copies of customer BOQ |

Candidate launch defaults: unit-price, fixed-price, time-based, and defined reimbursable/management-fee arrangements; allow different bases on different priced lines. Milestone billing uses existing Projects capability where suitable. Complex incentive/shared-savings, guaranteed maximum price, escalation/indexation, adjudication and government-specific tender compliance need separate evidence and an explicit scope decision in final pack. Do not advertise them from generic fields. A construction management fee can be calculated on eligible costs, but agency/principal assessment is separate and requires finance validation.

## 4. Project, contract, work item and allocation are different things

- A Project is the canonical execution/cost dimension in Projects. A site or zone is execution context, not automatically a new project, branch or warehouse. Reuse the work hierarchy and templates; inspect actual site/location support before extending.
- A commercial contract binds two parties and one tenant legal entity; one project may have several incoming or outgoing contracts. A contractor can be an upstream client in one engagement and a supplier/subcontractor in another. Directory owns the party identity. External counterparties need no login, subscription, portal or cross-tenant data exchange.
- A BOQ is a priced scope with hierarchical sections, stable line identifiers, description/specification, unit, quantity, rate and billing basis. Headers summarize children, not duplicate their values. For lump sum, stage weights and authorized amount are explicit; no invented physical quantities just to satisfy the software. Estimate, signed contract and current revised contract are distinct snapshots.
- A work package is an executable scope mapped to a project work node and optionally one or more priced contract lines. Example: excavation can be split by zone, measured quantity or responsibility, and a downstream earthworks package may map many-to-one or many-to-many to upstream BOQ lines. Internal work can occur before a customer contract exists, or on an owner-managed site with no matching subcontract obligation.
- Assignment records responsibility, dates, quantities or scope, and contractual references. Reassignment/cancellation affects remaining scope, not already performed work. Check overlapping exclusive assignments; an authorized excess or remeasurement is a separately explained event, not silent overwriting. Parallel crews working on different components may legitimately share a location; don't sum incompatible units.

## 5. Contract lifecycle without compulsory paperwork

**New awarded job:** create project/work context, record known commercial agreement, import/paste BOQ or add a few manual lines, set dates/currency/basis, record the signing/effective facts and attach source when available. Formal tender/quotation is supported when used, not a mandatory fictitious historical step. Sales quotation reuse must preserve the accepted source revision. Existing project import captures prior certifications, payments, advances, open items and remaining quantities with migration reconciliation, not fake new sales or repeated invoices.

**Formal tender:** opportunity and tender documents -> estimate with resources and planned quantities -> price/markup -> quotation revision and acceptance/award -> contract snapshot. Losing a tender must not create live stock, revenue or liability. Budget estimate differs from signed client amount and subcontract purchase amount. Internal cost and margin are permission-sensitive.

**Subcontract award:** select existing party (or create identity via Directory), choose scope/package and terms; enter or import downstream lines with independent quantities and pricing, link upstream scope only where useful. Reuse canonical Purchasing commercial commitment; do not create a second PO for the same liability or double count commitments. The exact one-to-one/one-to-many projection and owner command boundary require detailed source review in Research 05. Small firms can record an agreement already made without replaying a requisition and RFQ sequence. Preserve actual dates and evidence; never fabricate approval.

**Change:** register extra work, revised scope, quantity or rate as a separately tracked change. Distinguish physical work done, proposal, agreed amendment and billable entitlement. Record effective date and pricing basis. Freeze issued certificates and previous commercial snapshots; approved variations amend remaining/current scope and link to existing Projects changes, avoiding two independent budget revisions. For remeasurement contracts, valid measured excess may be payable under the original terms; do not universally insist on a formal variation for every extra unit.

**Close:** separate physical completion, handover, contractual final account, financial settlement and defects/retention obligations. A physically complete job can still have unpaid amounts or a release due. Close operational work without hiding open financial obligations. No forced write-off or deletion.

## 6. Measurement and settlement: preserve independent truths

For each relevant contract line preserve original quantity/value, revised entitlement, measured quantity, certified quantity/value, previous and current claim, invoiced amount, cash actually collected/paid, advance recovery, withheld amounts and remaining obligation. Cumulative reporting is derived from valid historical events and corrections; never store editable independent totals as competing truth. A measurement is not a goods receipt; a certificate is not automatically a tax invoice, a payment, a cost or recognized revenue. Downstream entitlement follows its own contract, not the upstream certification status unless a specific valid contractual condition says otherwise. Record an externally approved claim directly when known and allowed; richer measurement detail is available when necessary. Negative corrections need a type and reference; do not treat every negative quantity as waste or penalty.

Financial rules are intentionally deferred to Research 03: advance/retention balance, deduction ordering, taxes, direct-paid settlement, accrued liabilities, revenue recognition and corrections. No default statutory percentage or accounting entry is approved here. Subsequent finance design must preserve client funding versus fees versus cost reimbursement and distinguish principal-funded third-party costs from contractor obligations.

## 7. Repository ownership and reuse — pinned evidence

| Existing evidence | Proposed reuse or boundary |
|---|---|
| Projects manifest owns project, template, work node, task, milestone, budgets/versions, cost facts, commitments, billing rules/charges, changes and close | Construction must not create another project/cost ledger; it owns sector-specific contract/measurement/claim facts only where not already owned. Use approved Projects capabilities. |
| Module 23 pack §§685–687 explicitly defers construction certificates, retention and advanced subcontract; Purchasing owns commercial subcontract PO/commitment | This justifies an extension, not a replacement. Need reconcile detailed commitment link before implementation. |
| Sales manifest owns quotation/revision/acceptance/order/fulfillment | Reuse accepted quote; don't force goods fulfillment for construction service. Decide contract source linkage, not a second CRM. |
| Purchasing manifest owns purchase orders, approval/amendment, receipt/invoice links and requisitions | Reuse owner commitment/order lifecycle, not new purchasing workflow or duplicate commitment. |
| Research 01 records navigation, Inventory, Expenses, Payments and Projects evidence | Retain task-centric navigation, single transaction source, no direct cross-module writes. Validate actual code/API and policy gaps later. |

These are manifest/pack-level findings, not proof that every proposed flow already works. Construction's exact dependency graph, schema, interfaces and migration plan are final-pack tasks. Never make Real Estate Development a hard prerequisite to Construction or vice versa without proven domain necessity.

## 8. Practical UX test designs

One common workspace supports fast start (project, party, scope/basis and known terms), BOQ import from Excel with preview and per-row errors, and advanced contract detail only when relevant. Do not require typing an account code, creating a catalog inventory item for every work description, or configuring every possible deduction before recording a normal operation. Show the human name, project, current contract revision and status. Use one task surface; allow line paste, reusable templates and in-context linking. Users with authority can record a complete routine transaction directly; incomplete observations can be recorded without false financial effect. Show the next action only when needed. A project owner sees committed/actual/reported/unresolved numbers separately and can trace to original records. Validate with ordinary operators rather than only engineers.

## 9. Synthetic acceptance candidates (not executed)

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

## 10. Next increment and source register

Research 03: follow money and cost through actual site expense, owner funding, advance/custody, purchases, subcontract claims, material chargebacks, certification, invoicing, settlement, cash paid directly by owner, revenue recognition and period corrections. Use exact workbook evidence, contracts and finance owner source inspection. Produce numerical reconciliation fixtures and a decision matrix of economic event vs cash vs obligation vs cost vs revenue. This is a design research step, not authorization to implement. Explicit accounting/legal uncertainty must survive into final pack until resolved. Subsequently design UX journeys, run detailed source gap analysis and consolidate final canonical pack. Keep other verticals out of scope.

Public sources:
- S1 AIA, [Contract relationship diagrams](https://help.aiacontracts.com/hc/en-us/articles/1500009275822-Contract-Relationship-Diagrams).
- S2 AIA, [Construction manager as adviser](https://help.aiacontracts.com/hc/en-us/articles/1500009319141-Summary-C132-2019-Standard-Form-of-Agreement-Between-Owner-and-Construction-Manager-as-Adviser).
- S3 Procore, [Prime contracts](https://support.procore.com/products/online/user-guide/project-level/prime-contracts).
- S4 Procore, [Subcontractor payment application, including paper capture](https://en-gb.support.procore.com/products/online/user-guide/project-level/invoicing/tutorials/create-a-subcontractor-invoice).
- S5 Procore, [Commitment change order](https://support.procore.com/products/online/user-guide/project-level/commitments/tutorials/create-a-commitment-change-order-cco).
- S6 Nama, [Contracting overview](https://docs.namasoft.com/ar/modules/contracting/contracting-overview.html).
- S7 Nama, [Subcontract contract](https://docs.namasoft.com/ar/modules/contracting/contractor-contracting/contracting-contractor-contract.html).
- S8 Nama, [Subcontract measurement](https://docs.namasoft.com/ar/modules/contracting/contractor-contracting/contracting-contractor-execution.html).
- S9 Nama, [Contracting FAQ](https://docs.namasoft.com/ar/modules/contracting/contracting-faq.html).
- S10 RICS, [Construction project administration consultation](https://consultations.rics.org/constructionguidance/viewCompoundDoc?docid=17310164&partId=17310452&sessionid=&voteid=).
- S11 Procore, [Contract payment basis overview](https://www.procore.com/library/construction-contract-types).

Repository references: pinned SHA above; `docs/modules/23_ERP_SAAS_PROJECTS_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` §§685–687; `backend/Modules/{Projects,Purchasing,Sales}/module.manifest.json`. Prior Research 01 carries other source references. No changes pushed.
