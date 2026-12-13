# TODIR Construction — Operational UX Design Research

**Research 04 | 2026-12-13 | Product/UX design draft — not implementation authorization**  
Parent: `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md`  
Inputs: Research 01 (Field Reality & UX), Research 02 (Business Models & Contracting), Research 03 (Financial Operations & Cost Control).  
Repository reference: `ahmedAbdelal96/todir-erp`, pinned SHA `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`.  
Audience: Product Owner, business analyst, construction accountant, UX designer, frontend/backend architects, implementation agent, acceptance owner.

**Disposition:** deliver the task-level product interaction design for the construction vertical. Research 05 must reconcile each proposed operation against existing owner capabilities; the canonical Construction Design Pack will consolidate decisions, formalize missing contracts and freeze the authorized launch scope. This is not a parallel frontend governance manual, a wireframe implementation, or a claim of verified usability. No other industry is authorized here; Real Estate Development is the only other planned first-phase vertical.

## 1. Product decision and evidence

The ordinary employee must be able to complete real daily work without a second operational spreadsheet, accounting knowledge, or compulsory procedural theater. A small company may let one authorized person execute a transaction directly. A larger company may apply configured separation of duties and limits. **No blanket approval queue, no mandatory tender-to-payment pipeline, and no separate approvals engine.** Recording a completed real event is distinct from creating an unverified financial effect, but these are not mandatory separate screens. If facts and authority are sufficient, the owner command can complete the task in one user action. Preserve non-negotiable legal, financial, tenant, audit and stock integrity controls. If a required condition cannot be met, preserve a truthful authorized observation or draft when supported, explain what is missing, and assign the real resolution path. Never label a draft as posted.

### 1.1 Reopened evidence

All three prior research Markdown files and the Master Plan v1.1 were reopened for this increment. The original ZIP directory contains 31 XLSX workbooks; the two separately uploaded XLSX files were reopened too. Targeted OOXML cells were independently reread, without changing or recalculating originals. The sample is a concrete/finishing contractor, not representative field evidence for every trade. Names and customer details are not required in the design and must not be committed to the repository.

| Evidence locator | Direct observation | Consequence for interaction design |
|---|---|---|
| `191.xlsx`, `اعمال الخرسانات` D10/Q9 | 160 and 147.5 are separately recorded quantities in supply and execution columns | Separate receipt and measured-work forms; show relevant linked records but never auto-match the quantities or imply waste. |
| `191.xlsx`, `دفعات تحت الحساب` O4 | Funding allocation note exists; Research 03 documents its split-funding example | One receipt, allocation table and residual. Site filter does not turn one receipt into two cash records. |
| `191.xlsx`, `كشف حساب نهائي` J9/K9 and J10/K10 | J9 cached 158,600 and J10 cached 64,600; K9 and K10 use SUM(E:I), excluding J | System-composed statement with source-linked categories and full inclusion/reconciliation; never editable summary totals. The figures are stored values, not audited balances. |
| `مستخلص الفطيم.xlsx`, Sheet1 J10 | Formula `F10*H10*I10*-1` with cached -4,900 | Negative adjustment requires an explicit type and source; don't infer its economic purpose from sign. Cumulative certificate view and correction route. |
| `شيت مجمع تجريبى.xlsx`, workbook formula scan | 36 formulas containing external workbook reference syntax | Multi-site portfolio and drill-through, no spreadsheet-link dependence. |
| `شيت عرابي نهائي.xlsx`, workbook formula scan | Eight formulas containing external reference syntax | Migration preview needs to flag external links; do not trust missing source files or recalculate blindly. |

Research 01–03 additionally identify equipment day/hour, labor-only and supply-and-install contracts, owner direct payments, employee advances, office fees, prior/current/cumulative certificates and multi-site reconciliation. Treat these as inputs with their stated limitations, not legal terms of signed contracts. All examples and wireframe values below are synthetic unless explicitly labeled as workbook observations.

### 1.2 Existing TODIR rules that this design must preserve

Reopened root `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, `frontend/AGENTS.md`, `.agents/skills/erp-frontend-architect/SKILL.md`, and `docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md` at the pinned SHA. Targeted inspection of Projects, Expenses, Payments, Inventory route definitions and command palette registry confirms actual task routes and permission guards. Source presence is not proof of end-to-end behavior. Full endpoint and component discovery is a Research 05/design-pack obligation.

- One UI, common design system and one permission-driven navigation registry. Role prioritization is not a new permission system. All effectively authorized tasks remain discoverable. Effective legal-entity and branch access, record scopes, entitlement and activation are separate.
- Lists and inspectors are for browsing and reading; never place create/edit forms inline beside, below or within a browsing list. Explicit primary action opens a focused Dialog for quick entry; larger forms, grids and multi-line certificates use dedicated creation/edit routes. Row selection opens the appropriate existing detail inspector, preserving URL filters, pagination and scroll; complex record workspaces may have deep links. An editable line-item grid INSIDE a dedicated document form is not an editable browse list.
- Arabic-first market terminology, RTL-native layout, localized dates and numbers, smart ComboBox selection with authorized quick-create, contextual `?` help, and keyboard-first numerical input. No raw IDs, enums, technical error, invented permission, placeholder metric or arbitrary journal account selection for operational clerks.
- Use approved shared primitives, existing Dark Oxford Navy/slate/white visual language and tokens; no new framework or separate shell. Respect the governed six states: loading, empty, error/retry, no permission, partial and stale. Draft, pending, posted and reversed are business states in addition to these UI states.
- The frontend coordinates user intent, not financial or stock authority. Server validates every effect; app shell composes navigation, not business logic. Preserve TanStack Query scoped cache behavior, bounded lists and effective access. Do not claim an endpoint merely because a route exists.

## 2. External UX benchmark and product choices

Public official guides and vendor product pages accessed 2026-12-13. These demonstrate advertised/documented patterns; no independent product trial, timing measurement, or claim of comparative superiority was conducted. Exact references in §14.

| Source | Evidence | Adopt / avoid |
|---|---|---|
| Procore [S1, S2, S3] | Daily-log copying, internal entry on behalf of subcontractor, amount vs quantity based lines | Reuse context and template lines, not past actual quantities automatically; external subscription optional; show only relevant measurement columns. |
| Autodesk [S4] | Mobile offline availability depends on project download/synchronization | Clear connectivity, storage and sync state; do not advertise full offline financial posting. |
| Business Central [S5, S6] | Keyboard productivity and page/role personalization | Fast entry for office clerks; stable role-prioritized routes, not user-created security rules. |
| Odoo [S7] | Vendor bills can be entered without an earlier PO | Support real direct purchase paths where owner commands permit; no invented historical requisition. |
| Daftra [S8, S9, S10] | Certificate calculated from contract quantities, advances and deductions; custody can settle a supplier bill; contextual contract actions | Direct access from contract or work task; distinguish supplier-bill settlement from new expense. Avoid silent disappearing actions caused by policy prerequisites: show a reason to an authorized user when an action is unavailable. Do not copy their deletion or posting behavior. |
| Nama [S11, S12, S13] | Reusable work items, separate owner and subcontract chains, actual vs document dates, measurement evidence | Work categories are configurable references, not fixed screens per trade. Separate upstream/downstream; keep external certification evidence distinct. |
| Qidda [S14, S15], Myzan [S16], BuildTrack [S17] | Egyptian finishing-market product pages emphasize quick expense entry, photos, custody and live fees/statement | Compete on ordinary employee tasks, not menu count. Support photos as evidence and show custody/fee balance in context. Claims are marketing, not verified speed or accounting correctness. |

**Differentiation hypothesis:** local focused tools set the simplicity bar; broad ERP products set the integration and reconciliation bar. TODIR must meet both. Benchmark tasks in §12 must be measured with comparable permissions, dataset and policies, not compared by the number of features. No requirement for competitor visual imitation.

## 3. Information architecture: a project context, not another ERP

### 3.1 Global navigation and entry points

Use one existing shell, current company/legal-entity context, global command search, recent destinations and favorites. Add a Construction destination grouping using the existing registry and shallow hierarchy rules, not a parallel sidebar or module switcher that hides unrelated authorized tasks. Proposed first-level task groups (labels to validate):

| Group | Daily destination / Arabic label | Purpose |
|---|---|---|
| Site work | مواقع ومشروعات | Authorized project list, recent sites and site workspace. |
| Contracts | العقود والمقايسات | Awarded contracts, optional bids, work scope, changes and subcontract agreements. |
| Execution | الأعمال المنفذة | Daily activity, measurements, labor/equipment, package assignment, progress evidence. |
| Claims | المستخلصات | Client and subcontract lists, recorded claim/certification, corrections, retention/recovery as related tasks. |
| Site finance | حسابات المواقع | Contextual access to actual receipts/payments, expense/custody tasks and reconciled statement. |
| Management | متابعة المشروعات | Portfolio, outstanding obligations, financing, actual cost and forecast, exceptions with drilldown. |

No duplicate browse page for each trade or role. Existing purchasing, inventory, finance, expenses and projects destinations remain accessible from their canonical routes. Industry landing is prioritization and composition. A contextual task shortcut may open an existing owner form with validated site/work references and return URL. Do not copy its domain validation. If cross-domain interaction needs orchestration, the owner command contract and failure handling must be explicit in Research 05.

### 3.2 Site context and role views

On entry, ask for a site only if context is not already unambiguous. Show visible company/site context in each transactional form. Remember last authorized site per user and legal entity; revalidate on reload/scope switch. Never silently apply a previous site's values to a different site or change the project of an open form. Project and site/zone are separate concepts; not every site is a branch, legal entity, project or warehouse. Actual mapping depends on verified Projects/Inventory model. Users may work across projects only within effective scope. Multi-site allocation is a deliberately selected task, not a hidden exception to scope.

| Role/job (not fixed mandatory roles) | Default priorities | Hidden/restricted unless authorized |
|---|---|---|
| Site clerk / engineer | Record receipt, work done, site expense, daily labor/equipment; my drafts | Supplier rates, contract margin, GL, other sites |
| Storekeeper | Receive, issue, transfer, return, count | Sales prices and monetary valuation |
| Quantity surveyor / technical office | Contract BOQ, measurement, claimed/certified quantities, certificate draft | Cash posting and confidential cost rates unless granted |
| Procurement officer | Supplier/subcontract agreements, missing receipts, orders | Client margin and payment authority |
| Accountant / cashier | Payment/receipt, advances, reconciliation, statements, period corrections | Technical scope decisions without permission |
| Owner / project manager | Site status, actual vs forecast, unresolved exposures, obligations, drill-down | All subject to effective role and entity scope |

A sole proprietor can combine roles with appropriate permissions; no separate accounts or multiple employee identities required to complete normal tasks. A subcontractor is a Directory party, not automatically an IAM user. Optional future external portal is out of initial scope. The ordinary clerk must be able to register an already submitted paper certificate internally, without impersonation or fabricated approval.

### 3.3 Workspace sketch (read-only overview + explicit actions)

```text
TODIR / مواقع ومشروعات / مشروع مصنع أ                       [?]
Company: الشركة الحالية | Site: الموقع الرئيسي [تغيير]
[+ تسجيل حركة]   [الأعمال المنفذة]   [كشف حساب الموقع]
-------------------------------------------------------------
Receipts / spent / remaining custody / due amounts (per access)
Recent activity: date | operation | source | state | next step
Needs attention: only actual relevant unresolved tasks
[Open source] [View all] — no embedded creation or edit form
```

Primary actions are permission-aware. `+ تسجيل حركة` opens a compact task chooser only when the user does not know the task; direct shortcuts skip it. No mandatory wizard for every entry. A user with only receipt permission lands on receipt task, not a denied overview. No personal financial information in inaccessible widgets. Empty overview explains how to start; an unauthorized section is not disguised as zero.

## 4. Interaction grammar and form design contract

Use four composable interaction types, not a custom screen for every trade:

1. **Focused quick entry:** known site, few user decisions (usually 1–4 inputs beyond prefilled context) -> modal, save/record and optionally save-and-new. Show amount/date/party/payer facts when necessary; do not remove material data just to achieve an arbitrary field count.
2. **Focused document:** several lines, independent quantities, split allocation or moderately complex transaction -> dialog or dedicated route based on complexity. Header context fixed during entry, editable grid is part of form, live *preview* totals; server is final authority.
3. **Dedicated workbench:** BOQ, certificate, import, reconciliation, financial correction -> full-page isolated create/edit task with explicit outcome. Read-only source preview can be a contextual reference, not an editable list next to a form. No permanent panel of unrelated actions.
4. **Inspector / statement:** read-only, clear source links, audit and action buttons; editing opens focused form. Back restores list state. A confirmation is not an approval: confirm only irreversible/high-impact actions; don't confirm every save.

Default facts: authorized company/site, current user, currency when certain, date suggested as today (editable actual occurrence date), known supplier/contract/UOM where user selected a source. Display defaults visibly. Never default an actual amount, quantity, payment status, receipt number, external certification or signed approval from a previous transaction. Suggest recent choices with explicit selection; do not turn suggestion into fact. Quick-create master data only when permitted and enough identity information exists; otherwise preserve unresolved descriptive evidence without fake master records. Do not ask for UUID, account number, tax code or semantic fact category from a clerk; owner configuration supplies these where legally valid. Required field labels show reason when not obvious. Advanced fields only when relevant.

**Save actions:** use specific effect language, e.g. `تسجيل المصروف`, `حفظ مسودة`, `تسجيل الاستلام`, `إصدار الفاتورة` where true. No generic `اعتماد` button unless a real approval exists. One valid routine action can reach its final owner state without approval if policy and authority allow; do not create approval records to fake historical events. If only capture is possible, action says `حفظ للاستكمال` with what remains. Success receipt shows reference, current state, actual amount/quantity, next action if any, and `تسجيل حركة أخرى` where helpful. Do not claim success from network submission before owner confirms.

## 5. Task catalogue — proposed launch interaction coverage

Task IDs are traceability labels, not new API routes or permissions. All route names and owner contracts must be checked in Research 05. Each row specifies a user job; a job may be implemented by existing owner forms with context rather than new Construction page. An authorized user should find normal daily actions within two meaningful navigation choices from their default site/workspace (proposed target, excluding login and scope selection).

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

## 6. Detailed journeys and screen behavior

### 6.1 Site expense: fast lane versus legitimate alternatives

Start from `تسجيل مصروف`. Site and date visible and prefilled if safe. Select expense category using known references (search common terms, recent choices). Enter amount, choose `دفعت منين؟` (عهدتي / خزينة الشركة / من حسابي الشخصي / المالك دفع مباشرة) only among available supported paths. Select actual payer/account only if ambiguous. A photo or attachment is offered; missing evidence handled by the expense owner's policy, not mandatory for every small transaction. Notes are optional unless needed for a particular type. For a normal authorized, funded expense use one final action. Show expense reference, balance and status. `تسجيل مصروف آخر` clears amount/date-specific evidence and preserves chosen site and explicitly retained context.

Synthetic example: 1,500 EGP transport from custody balance 10,000 -> remaining 8,500 when properly applied. Personal payment -> employee reimbursement exposure, not immediate company cash decrease. Company cash -> canonical payment/account effect only when actual payment occurred. Owner paid -> external fact, role classification and approved settlement rules from Research 03; not company cash. If amount exceeds custody, ask actual additional source or keep expense as reported pending allocation. Never assume employee borrowed or company paid the difference. If supplier invoice already exists, route to its settlement and avoid recording duplicate expense. Do not put generic `مصروف` on every material purchase; quick picker must distinguish bought goods, service expense and existing payable settlement.

### 6.2 Materials received / used with imperfect paperwork

`استلام خامات` starts with site/warehouse context and supplier, delivery date/reference, actual item and quantity. If user selected a PO, offer its open lines and remaining quantities, without forcing use of a PO for a permitted direct receipt. Multi-line receipt uses isolated form with searchable item/UOM and row errors. Allow multiple trucks/delivery notes; a repeated note number raises contextual duplicate check. Unknown price does not become zero valuation. If stock owner supports direct physical receipt with valid valuation, use it; otherwise save accurate report and expose unposted stock separately. `صرف خامات` uses known stock availability, usage purpose and executor; any override is the existing permissioned Inventory policy, not a Construction bypass. Free-issued/chargeable/owner-owned materials distinguish ownership and responsibility; if supported owner contracts do not yet exist, flag for Research 05. Show remaining custody/stock only from canonical records. Concrete delivery and labor quantities do not update each other automatically.

### 6.3 Site funding and custody (one transaction, several allocations)

`استلام دفعة` asks who paid, who actually received the funds, amount/date and payment evidence. The normal receipt opens existing Payments path. `توزيع على المشروعات` expands only for multi-site amounts; grid has project, allocated amount and optional contract/purpose. Example 250,000 -> 50,000 + 180,000, unallocated 20,000. Display whole receipt once, subtotal and residual, prevent concurrent excess. No cross-legal-entity allocation through ordinary site flow. If payer is owner and recipient is an external supplier, use `دفع المالك مباشرة` and show no treasury movement. Choose responsibility according to actual contract: company's liability settled or owner's own obligation or not yet known. Do not expose manual journals to clerk. Show recorded external event and accurate financial effect or pending status.

`تسوية عهدة` starts from an employee's actual advance record; choose expense, existing supplier bill or return balance as distinct actions, not three variants of an expense. Show amount issued/applied/returned/open. Provide links to originals, no double cost. If supplier-bill-from-custody path lacks canonical support, capture and route to finance without falsely marking bill paid; mandatory implementation gap if launch includes it. Research 03 FIN02 numeric oracle remains authoritative; no invented accounting from visual totals.

### 6.4 Daily work, equipment and crew capture

Small job: one measured work item or shift. Larger job: `تسجيل يوميات الموقع` opens dedicated daily-entry document with site/date header, work, equipment and labor rows only when relevant. Can paste tabular quantities into rows. Use work item and contractor/crew/equipment references, actual hours/qty, unit and evidence. Copy previous day **template/context only** by default; clear actual quantity, hours, payment, certification, dates, references and evidence. An explicit repeat-actual action may prefill figures only with clear new-date confirmation and duplicate checks; no auto-submission. Same equipment may have working and idle time; show distinctions if contract supports them, not an invented cost. Daily operational record is not automatically a payroll, supplier invoice, or approved client quantity. Retain distinct measurement, commercial entitlement and cost states. New work category can be configured without adding screen/table per specialty. Support time-based and amount-based lines; do not force m3 values on lump sum or percentage-only claims.

### 6.5 Contract, BOQ and allocation workbench

List contracts read-only with customer/subcontract direction and effective state. Awarded contract can be created directly; optional tender and estimate from Sales source when used. Dedicated form: identity and scope first, then lines and terms. Import/paste BOQ with stable line codes, parent/group, unit, quantity, rate, basis; show source column mapping, row-level errors and totals before commit. Group headers are summaries, not additional priced lines. For fixed price show contract amount and milestone/weights rather than fictional physical quantity. Simple contract can be a single agreed line. Advanced terms (retention, advances, eligible cost fee basis, material responsibility) progressive disclosure; require actual contractual basis. Estimate differs from signed snapshot; show original/current value separately. No forcing every contractor to define a full cost catalogue before recording an already awarded job.

`إسناد أعمال` starts from chosen package. Show planned scope, currently assigned and remaining where comparable. Self-work vs subcontractor vs mixed; support zone split and independent downstream quantities/rates. Same company may be upstream customer contractor on one contract and subcontractor on another; no global role flag. Check duplicate scope, incompatible units, exclusive overlaps. Allow documented changes by authorized owner; do not silently reduce historic work or overcommit without policy.

### 6.6 Certificate editor: no retyping prior quantities

Dedicated creation route (not a form embedded in certificate list). Start from active contractual basis and period; support direct recording of external paper certification without a separate invented prior measurement or internal approval. When existing approved measurement is linked, prefill as a source proposal and show provenance. Prior accepted/certified values come from authoritative history at selected cutoff and are read-only; only enter current claim/measurement and accepted value where role permits. Support cumulative entry mode by calculating delta against prior, and incremental mode; user must select/see mode, no ambiguous field. For amount-based contract display amount or percentage fields with contractual limits instead of quantity/unit. Keep material stored and installed separate to prevent double certification.

```text
مستخلص مقاول باطن جديد | عقد الأعمال الخرسانية | الفترة ...   [?]
الحالة: تسجيل مطالبة / تسجيل مستخلص معتمد بالفعل (if authorized)
البند | الوحدة | المتعاقد عليه | السابق المعتمد | الجاري المطلوب | الجاري المعتمد | التراكمي | الفئة | القيمة
...
إجمالي أعمال الفترة            100,000
استرداد الدفعة المقدمة           20,000
ضمان الأعمال                     5,000
صافي المستحق الجاري             75,000     (illustrative, before tax)
السابق المدفوع / المتبقي         separately sourced
[حفظ مسودة] [تسجيل المستخلص]  — action depends on actual state and authority
```

Show contracted, executed, claimed, accepted, invoiced and paid as separate facts. Subcontract and client certificates remain independent. A quantity over contract is not always illegal: show policy/variation basis, distinguish remeasurement vs unagreed extra; if unsupported, preserve actual measurement and resolve before financial claim. Negative line requires classification and source; issued certificate corrections use owner correction and never overwrite earlier cumulative history. A clerk entering a paper certificate records the real external signatory/reference/evidence, not an in-app pretend signature. Preview previous/current/cumulative gross, advance recovery, retention, allowed deductions, tax according to verified owner rules, current payable and actual paid separately; do not conflate net commercial payment and statutory invoice base. Research 03 FIN06/FIN07 remain numeric test fixtures. Print/export from saved version with bilingual date, units and contract identity; no editable issued totals.

### 6.7 Statement and end-of-day review

`كشف حساب الموقع` is the replacement for final-account spreadsheet, not a bank statement or legal invoice. Select period/cutoff, project and contract if relevant. Display receipts/funding, external owner-paid amounts, company cost, managed cost, committed/actual, billed, collected, due, advance/retention, fee basis/value only if relevant and authorized. Explain each measure and source, link categories to owner records, show last updated and cutoff. Avoid double counting stock issue and supplier bill or owner external payment. Portfolio sums comparable base currencies and scope only, never mix raw currencies; disclose pending/unallocated/unreconciled counts and effects separately. Never label a difference between funding and costs as profit. Office fee shows eligible/excluded categories and prior fee/delta as Research 03 specifies. A print view has a clear scope and as-of date and distinguishes operational from statutory balances. Export is for sharing/reconciliation, not necessary for daily computations.

## 7. Exception design — do not create an approval bureaucracy

### 7.1 Decision logic for an action

```text
Authorized capture? no -> refuse and explain scope; don't store sensitive facts.
Yes -> Validate minimum event facts and source identity.
    Invalid input -> preserve allowed form fields and show exact correction.
    Complete and lawful owner operation + authorized effect -> perform it directly.
    Actual configured approval / external contractual condition unmet -> capture the truthful state, route only that required task.
    Missing posting dependency / unresolved economic classification -> save supported draft or observation, no false financial effect.
    Network uncertain -> reconcile original command outcome using stable request identity; never duplicate.
```

Do not make a generic workflow engine or queue for every form. Reuse My Work/Notifications where available and supported, not another approval inbox. A real unresolved case has source, reason, responsible role/person, age, next action and current state; closure is owner-confirmed. No invented due dates or approval history. A configurable notification/due policy should not create repetitive alerts. Small owner-managed company can see relevant unresolved items in same task view and resolve directly when authorized. A pending observation must not grow into a shadow stock/financial ledger. Determine ownership and retention in Research 05; where no supported observation path exists, explicitly implement a minimal owner-supported path or narrow scope, never quietly claim capability.

| Situation | User-facing Arabic copy (candidate) | Available action / protection |
|---|---|---|
| PO missing but delivery happened | الخامات وصلت، لكن أمر الشراء غير مرتبط. | تسجيل الاستلام وفق المسار المسموح، أو حفظ الواقعة للاستكمال. Never fake PO. |
| Stock not sufficient | رصيد النظام لا يكفي للكمية المسجلة. | عرض الرصيد، تسجيل الواقعة أو مسار التسوية المسموح. No fabricated stock. |
| Existing supplier invoice | توجد فاتورة بنفس المرجع لهذا المورد. | عرض الفاتورة، تسجيل سدادها أو توضيح اختلاف المستند. Exact replay returns original result. |
| Closed period | تاريخ العملية داخل فترة مالية مغلقة. | حفظ تاريخ الواقعة، إظهار معالجة المحاسب؛ لا تغير التاريخ تلقائياً. |
| Partial claim rejected | تم قبول جزء من الأعمال؛ الكمية الباقية محل مراجعة. | Show accepted/disputed separately; linked correction. |
| External owner payment | هذا المبلغ لم يمر بخزينة الشركة. | Record external payment, classify obligation, no cash effect. |
| Insufficient authority | لا توجد لديك صلاحية تنفيذ هذا الإجراء. | Hide unauthorized controls; permitted capture remains possible only with its own authorization. No exposure of restricted data. |
| Uncertain network result | لم نتأكد من نتيجة الحفظ بعد. جارٍ التحقق من نفس العملية. | Check/retry same command, no second payment. |
| Stale amount/version | تغيرت بيانات المستخلص منذ فتحه. | Compare changed source, preserve entered values and ask to reapply/recalculate; no last-write-wins. |
| Missing evidence | يمكن حفظ البيانات الآن، ويلزم استكمال المستند قبل [specific effect]. | Preserve truthful status; direct operation if policy explicitly permits missing receipt declaration. |

### 7.2 Status vocabulary and visibility

Avoid one universal status enum. Display actual source-owned dimensions: `مسودة` / `مسجلة للاستكمال` for supported reported facts, `منفذة` for physical activity, `مطالب بها` / `معتمدة تعاقديًا` for commercial claim, `مفوترة` for actual invoice, `مسددة جزئيًا` / `مسددة` for settlement, `مرحلة محاسبيًا` only for confirmed posting, `مصححة` / `معكوسة` as applicable. Optional company approval shown only when active. Do not mark a supplier paid because a certificate is approved, or a job closed because paid. User need not view all dimensions for every task; show the material ones and a short explanation. Report pending totals separately and use text plus icons, never color alone.

## 8. Keyboard, mobile, import and accessibility

**Desktop office:** dedicated entry grids support Tab/Shift+Tab, directional keys in the grid, Enter to commit current cell/row consistent with existing primitive, add-row shortcut, numeric keypad, paste rectangular data, undo unsaved edits, row error navigation, visible editable/read-only cells, sticky header/totals where appropriate. Do not globally hijack browser shortcuts or make Enter finalize a payment. Keyboard-only completion of common entry path, focus returns to invoking button, no modal focus escape. Shared glossary for Arabic/English and visible direction-aware numbers. Search by code/name/reference and Arabic aliases, server bounded search. No free-text master references; quick-create only permitted legitimate records with required minimum fields.

**Mobile site:** target widths 360–430 px as candidate envelope, 390 px actual acceptance viewport alongside 768 and 1440. Prioritize project/date, essential fields, numeric input type, photo attachment and primary action. Single-column focused form; long certificate/BOQ remains possible through responsive row cards or deliberate dedicated grid viewport, not entire page overflow. Do not force phone user through desktop 20-column table for expense entry. Accessible labels, focus, keyboard, readable errors, touch targets (aim 44 CSS px on primary mobile actions), sufficient contrast, no color-only state. Actual governed component and WCAG expectations checked during final design; no compliance certification claimed.

**Connectivity:** research supports need for site connectivity tolerance, not full offline ERP on day one. Required launch behavior: detect lost connection, preserve permitted active form inputs while session is valid, clearly distinguish unsent/local vs server-saved, reconcile ambiguous response using stable idempotency key and owner lookup. No local confirmation of cash, inventory, claims or statutory effect. Do not store sensitive records in unscoped browser localStorage, cache another tenant's data or allow offline permission bypass. Persistent offline capture, encrypted device store, queued sync, device revocation and conflict resolution are a distinct capability requiring evidence and approved security design; deferred by default unless pilot proves necessary. Existing POS offline is not automatically reusable for construction finance.

**Bulk entry and migration:** accept validated copy/paste and XLSX import for supported BOQ/opening records and repeatable owner operations (not arbitrary spreadsheet formulas as business rules). Preview mapped rows, reject unknown mandatory references, show duplicate candidates and totals, report external formula/reference errors; never silently replace formula failures by zero. Choose all-or-nothing for linked financial documents; independent bulk rows may partially succeed only with explicit per-row outcomes, owner contract and stable retry. Existing job cutover is separate workflow for quantities, prior certs, advances, retained balances, AP/AR, stock/custody and source reconciliation. Show cutover date, opening reconciliation and authorized approval only where genuine go-live requirements demand. Export printable source-linked report, allow appropriate redaction. No continuous Excel integration required for supported daily jobs.

## 9. Data integrity and permission interaction requirements

- Every write carries canonical owner source identity, scope, stable operation/idempotency token, appropriate optimistic version and dates (actual event vs server recorded vs financial effective). Enforce server-side, don't trust hidden input fields. Exact retry returns same result; same key changed payload conflicts. Prevent double-click but don't rely on it for correctness.
- Multi-owner combined task requires explicit transaction boundary or durable orchestrated state with confirmed per-step results, retry/recovery and no duplicate effects. Example paid purchase may produce receipt, invoice and payment. If only receipt succeeded, display that fact and remaining action. No all-success toast when payment failed. Research 05 must establish actual available contracts and atomic guarantees, not a frontend saga that repeats POSTs blindly.
- All scope changes abort old requests, invalidate scoped cache and clear unauthorized record data. Draft recovery keyed by tenant/entity/user/project and policy. Never reuse another site's payer/account silently. Logout and revoked membership handle local data securely. Unauthorized context selection rejected by backend.
- Audit captures actor, actual date, source, version, correction reason and genuine external evidence. Posting/correction is owner-controlled. Report as-of and freshness visible; stale client metrics not used as transaction authority. Numeric calculations in preview explicitly provisional; server recomputes with contract snapshot, rounding and tax policy. No new ledger, payment engine, approval engine, inventory system or parallel project database.

## 10. Reuse map and unresolved integration questions

Pinned route evidence: `frontend/modules/projects/routes.tsx` includes `/projects`, resource-load, templates and project record workspace; `frontend/modules/expenses/routes.tsx` includes self-service, review, advances, reimbursements and reports; `frontend/modules/payments/routes.tsx` includes incoming/outgoing/transfers and payment detail; `frontend/modules/inventory/routes.tsx` includes balances, movements, transfers, counts and adjustments. `frontend/app/shell/command-palette-registry.ts` has permission-aware quick actions. These establish viable reuse candidates, not proof that project-prefilled launch, single-action direct operation, or all required financial settlements work today.

| Proposed capability | Candidate owner | Research 05 proof required |
|---|---|---|
| Site/workspace context and project cost | Projects | project/work node/site mapping, scope access, source dimensions, query composition, typed handoffs and return-to-source links |
| Simple and paid site expense | Expenses + Payments | current lifecycle and required approvals, direct allowed command path, attachment/missing receipt policy, exact project allocation and custody source |
| Receipt and issue from site | Inventory + Purchasing | direct receipt and valuation, negative-stock handling, stock ownership/custody, permitted write vs capture-only distinction |
| Existing supplier invoice paid from custody | Expenses/Payments/Subledger | supported settlement owner and accounting evidence, not assume existing expense application is sufficient |
| Owner direct payment and split funding | Payments/Subledger + Construction read model | supported non-cash settlement, payer identity, multi-project allocation, principal/agent and legal rules; no fake treasury |
| Labor/equipment and measured work | Construction + Projects/HR/Service as appropriate | source classification, operational vs payable quantity, cost ownership, duplicate prevention |
| Client/subcontract certificates | Construction + Projects + Purchasing + Invoicing | contract boundary, actual existing change/billing interfaces, retention/advance/partial certification and invoice/legal mappings |
| Portfolio and statement | Projects/source-owned read models, possible Analysis | authoritative numerator/denominator, scope/freshness, financial visibility, as-of and reconciliation |
| My Work and exceptions | Existing platform capabilities | durable assignment/notification support, authorized resolution, direct task return; not new workflow system |

If a mandatory owner capability is missing, add it once at the correct owner boundary through a reviewed contract (or explicit supported scope limit), not a generic frontend workaround. Do not use new broad industry framework to solve a concrete form issue. Final pack must list exact endpoints, permissions, states, source and correction semantics, UX acceptance, and migration. This research intentionally does not assign implementation route or database names for new functions before code gap review.

## 11. Localization and contextual help

Use Egyptian/Arabic-market terminology validated with actual users and existing glossary: `مقاول باطن` (subcontractor), `مقايسة / جدول كميات` (priced BOQ), `مصنعية` (labor-only charge), `عهدة` (advance/custody, not a customer advance), `دفعة تحت الحساب` (payment on account; distinguish actual type), `مستخلص جاري` (current progress claim/certificate, distinguish its status), `ضمان الأعمال / محتجزات` (retention), `استرداد الدفعة المقدمة`, `أعمال إضافية`, `أمر تغييري`, `كشف حساب الموقع`. English equivalents should preserve meaning, not generic accounting translations. Do not use ambiguous `المتبقي` without specifying remaining cash, contract quantity, due or retention. Contextual `?` provides two short explanations: what this task records and what it does/does not affect; optional example; links to related owner task. No tutorial wall, no mandatory walkthrough or modal tip every visit. Screen copy should be professionally understandable to employee, not developer language or colloquial slang in statutory documents. Printed reports use stable legal names and clear currency/date/unit.

## 12. Acceptance plan: measure the employee's real job

Targets below are proposed usability thresholds, not benchmark results. Test the supported happy path with authorized user and known site; don't conflate typing time for a 50-line certificate with a two-field expense. Measure from task prompt to confirmed durable outcome, include time spent finding action and errors, exclude login/setup only when separately measured. Pilot at least one ordinary site clerk/engineer, office technical user, accountant and owner; include a small specialist and a general contractor with multiple subcontractors. Aim for 5–8 representative participants across roles initially; qualitative pilot, not statistically representative. Use anonymized data with consent; do not share workbook names/financial details with competitor trials. No coaching on first attempt, allow natural assistance in second run, record confusion and reason for every failure. Compare equivalent actual scenarios, plan/permissions and data conditions with accessible competitors and current spreadsheet workflow, not marketing promises. No user testing done yet.

| Metric | Proposed acceptance threshold |
|---|---|
| Known-site routine expense | Median 30–60 seconds, no accounting knowledge, no approval detour if policy permits |
| Find normal authorized daily action | At most two meaningful navigation decisions from site/work home, no wrong-module hunt |
| Enter 10 existing daily rows | Candidate <= 3 minutes using keyboard/paste; measure and adjust from pilot baseline |
| Resume missing-information case | Preserve every valid entered field and clear next action, no duplicate entry |
| Posted vs pending comprehension | Every participant can tell whether stock/cash/invoice actually changed before leaving; critical misunderstanding fails |
| Supported business journey | No manual parallel spreadsheet computation or duplicate data entry; exports allowed for sharing |
| Data integrity | Zero incorrect/double effects, unauthorized disclosures or silent financial differences in deterministic tests |
| Performance | Measure actual route and interaction on representative device/network; no invented SLA or arbitrary million-row certification |

### 12.1 Scenario-driven acceptance matrix

These scenarios complement Research 02 and FIN01–FIN16, not replace them. Each includes UI task, persisted owner result and negative/exception path as applicable. All examples are synthetic. Use bounded real-stack tests after implementation, plus human observed use. No requirement to rerun unrelated large suites repeatedly during development.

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

### 12.2 Implementation evidence (future, not executed)

For each required task: source capability and business rule, real UI entry path, backend permission/scope, real persisted effect, reconciliation/correction, relevant UI states, real-browser Arabic/English and responsive evidence. Existing frontend manual/skill determines applicable typecheck, architecture, localization, API drift, real Playwright and accessibility gates after final change. Backend gates according to actual touched owners and AGENTS. Human pilot evidence remains distinct from automated tests. No need to test arbitrary massive datasets; measure representative job size and targeted concurrency/double-submit risk. No code or tests run in this research increment.

## 13. Decision register and handoff to Research 05

| Decision | Status |
|---|---|
| Direct authorized routine operation, optional company approvals | Product Owner direction; binding for proposed design, subject to non-negotiable owner controls. |
| One shell, shared registry, no duplicate forms or mixed browse/edit | Existing repository governance; preserve. |
| Capture once, truthful status, no external subscriber required | Established research direction; owner-contract implementation still to validate. |
| Mobile-friendly web and safe retry required; persistent offline deferred unless evidence | Proposed scope decision, not a claim current code supports it. |
| Role-prioritized site workspace, six groups and task catalogue | Proposed UX structure; validate with users/code before final pack. |
| 30–60 second expense and other time targets | Pilot hypotheses; revise from measured evidence, not guarantees. |
| Exact financial treatment, retention/advance, direct settlement, country rules | Open per Research 03; no legal/financial authorization from UX. |

**Next executable research task:** Research 05 — Code Gap Analysis & Integration Design. Use task IDs UX01–UX19 and acceptance U01–U22 as traceability rows. For each, inspect actual backend controller/service/repository/manifest/shared contracts and frontend page/forms/routes/state, classify `reuse unchanged`, `reuse with contextual adapter`, `extend owner`, `new Construction domain`, or `blocked / deferred`. Pin exact SHA; verify no existing functionality duplicated. Identify smallest necessary shared industry foundation and UI integration surface, no speculative generic platform. Resolve owner contract and financial/legal constraints with Research 03 before consolidating final pack. Continue Real Estate Development research before locking common foundation. All research increments are supporting evidence to consolidate into the canonical pack; do not require the agent to reconcile contradictory drafts. No repository changes authorized or made.

## 14. Source register and limitations

Internal references: preceding local Markdown documents named at top; original uploaded workbook locators in §1.1; pinned [repository](https://github.com/ahmedAbdelal96/todir-erp/tree/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938), governance, route and command-palette files cited in §§1.2 and 10. External sources accessed 2026-12-13; documentation/advertised features only:

- S1 Procore copy daily log: https://support.procore.com/procore-mobile-android/user-guide/daily-log-android/tutorials/copy-a-daily-log-android
- S2 Procore subcontract invoice on behalf: https://v2.support.procore.com/product-manuals/invoicing-project/tutorials/create-an-invoice-on-behalf-of-an-invoice-contact/
- S3 Procore specialty contractor progress billings: https://support.procore.com/products/online/financial-management-user-guides/specialty-contractor-financial-management-user-guide/Progress_Billings_Tool
- S4 Autodesk mobile sync/download considerations (issues): https://help.autodesk.com/cloudhelp/ENG/Build-Issues/files/issues-on-autodesk-construction-cloud-mobile-app/issues-on-mobile-ios/Issues_iOS_Sync_and_Download_Considerations.html
- S5 Business Central keyboard shortcuts: https://learn.microsoft.com/en-us/dynamics365/business-central/keyboard-shortcuts
- S6 Business Central workspace personalization: https://learn.microsoft.com/en-us/dynamics365/business-central/ui-personalization-user
- S7 Odoo vendor bills: https://www.odoo.com/documentation/master/applications/inventory_and_mrp/purchase/manage_deals/manage.html
- S8 Daftra certificate creation: https://docs.daftra.com/user_manual/دليل-شرح-كيفية-إنشاء-مستخلص-جديد/
- S9 Daftra supplier bill from custody: https://docs.daftra.com/user_manual/كيفية-تسوية-عهدة-موظف-بسداد-فاتورة-مورد/
- S10 Daftra contract lifecycle: https://docs.daftra.com/user_manual/دليل-متابعة-عقد-المقاولات-من-الإصدار-ح/
- S11 Nama standard work items: https://docs.namasoft.com/ar/modules/contracting/setup/contracting-standard-terms.html
- S12 Nama owner-side cycle: https://docs.namasoft.com/ar/modules/contracting/project-contracting/contracting-owner-cycle.html
- S13 Nama measurement/approval/delivery: https://docs.namasoft.com/ar/modules/contracting/project-contracting/contracting-measurements-and-approvals.html
- S14 Qidda product page: https://qidda.app/
- S15 Qidda custody: https://qidda.app/features/custody/
- S16 Myzan product page: https://myzan.co/ar
- S17 BuildTrack product page: https://ebda3-eg.com/BuildTrack/about/

No field observation, interviews, full workbook recalculation, signed-contract review, competitor runtime trial, browser prototype, running TODIR verification or formal finance sign-off performed in this increment. Search results/public documentation used for benchmark, not independent claims about actual competitor quality. Financial effects described are design constraints and synthetic oracles inherited from Research 03, not statutory instructions. Targeted source inspection is not full code gap analysis. The uploaded private workbooks remain unchanged and should not be committed. **Status: RESEARCH 04 DRAFT DELIVERED — Research 05, final technical design and human UX validation remain open.**
