# TODIR Construction — Financial Operations, Site Funding, Cost Control & Certificates

**Research 03 | 2026-12-13 | Research baseline proposal — NOT implementation authorization**

Parent: `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md`. Predecessors: `TODIR_CONSTRUCTION_FIELD_REALITY_AND_UX_RESEARCH_01.md` and `TODIR_CONSTRUCTION_BUSINESS_MODELS_AND_CONTRACTING_RESEARCH_02.md`. Repository reference: `ahmedAbdelal96/todir-erp`, pinned SHA `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`. Construction first; Real Estate Development is the only other initial vertical. This study is input to the eventual canonical Construction Requirements & Technical Design Pack, not a parallel governance document, independent accounting engine, legal opinion, or permission to implement.

## 1. Executive product decisions

A contractor must be able to record money, expenses, materials and completed work after they have actually happened, without inventing missing documents or being sent around ERP menus. The normal authorized, valid operation completes directly. Approval chains are NOT mandatory by default. Organization-specific controls may be enabled where needed, and genuine contractual certification, financial integrity, authorization and legal controls remain enforceable. Recording an already certified external certificate is not a request for a second external certification. Existing module-specific mandatory safeguards must not be bypassed through a construction shortcut. If an existing workflow is unnecessarily cumbersome, assess a narrow canonical owner change rather than an exception to security.

**Decisions proposed for the final pack:**

- Capture a business fact once. Separate actual physical work, contractual valuation, posted financial obligation, cash movement, settlement and accounting recognition. These are business meanings, not six mandatory screens.
- Treat site funding, contractor/customer advances, employee custody, reimbursements, external direct payment, and company cash as distinct. No fictitious bank or cash movements to make reconciliation easy.
- Retain a single writer per financial/stock entity; reuse Projects for operational cost facts and profitability dimensions, Subledger for party settlements, Payments for real money movements, Ledger/Accounting for posting, Invoicing for statutory documents, Tax for tax calculation. Construction owns the contract-specific commercial calculation and evidence, not their accounting records.
- Use an understandable site statement plus independent party balances, cash/custody, contract valuation, retained amounts, unallocated funds and actual costs. Never label receipts minus payments as profit.
- No compulsory subscription, portal, digital signature workflow or software adoption by the owner, consultant, supplier or subcontractor. Capture their paper/Excel evidence internally when authorized.
- No shadow spreadsheet needed to finish supported daily workflows; bulk entry, Excel import/export, printable statements and corrections are first-class product needs. Legal/finance uncertainties must be resolved before the corresponding production feature is enabled, not guessed by the coding agent.

## 2. Field evidence: re-opened source files, not a generic construction textbook

The prior research recorded the sample as 33 XLSX files / 330 sheet entries. In this increment, reopened both predecessor research files and targeted original XML cells from two archived workbooks; did not recalculate the entire sample. All references below are internal research locators, not permission to publish source workbooks or personal identifiers. Treat cached values as observations, not audited balances. The sample is a concrete/finishing contractor, not representative of all contractors.

| Source locator | Observed fact | Product implication |
|---|---|---|
| `191.xlsx`, `اعمال الخرسانات`, D10/G10/H10 | Delivered quantity 160, rate 2,000, formula quantity × rate = 320,000. | Purchasing/receipt and supplier payable evidence are distinct from measured labor. |
| Same sheet Q9/S9/T9/U9 | Current work quantity 147.5 × 450 × 100% = 66,375. Supplier line includes more than one location; no valid conclusion about waste from subtracting 147.5 from 160. | Independent subcontract measurement basis; do not automatically derive labor claim from goods receipt. |
| `خاص باعمال الموقع`, C10:J13 | Excavator two days × 5,500 = 11,000; another entry is lump-sum 2,000; compactor one day × 5,500; labor three days × 500 = 1,500. | Simple resource/expense capture with quantity and basis, not a mandatory timesheet or equipment master for every external hire. |
| `دفعات تحت الحساب`, N4/O4 | 50,000 marked as part of a 250,000 owner payment split between two sites. | Source funding record plus allocations; do not recreate a separate bank receipt for each site. |
| Same sheet D8/M8 and N9/O9 | A 245,000 direct owner-to-contractor payment is recorded. The two references may describe the same event. | Link source evidence; no automatic duplication, no fictitious treasury receipt/payout. Establish legal obligation before settlement. |
| `كشف حساب نهائي`, E9:K10 | K9 `SUM(E9:I9)` excludes J9 = 158,600; K10 excludes J10 = 64,600. | Derive totals from typed source rows; never silently omit categories. |
| Same sheet F12/H13/I13 | Prior office payments 227,000; rate 5%; `I13=(K9*H13)-F12`. | Fee basis, rate, prior collections and net collectible must remain separate. |
| `مستخلص الفطيم.xlsx`, Sheet1 B7:J13 | Certificate 5, prior/current/cumulative quantity columns and rate/percentage. J10 = -4,900 through an explicit negative multiplier. | Support reasoned, linked reductions/corrections; negative sign alone cannot determine whether correction, material recovery, discount or another deduction. |

**Arithmetic audit example, not an account restatement:** stored K9 is 5,708,085.50 and K10 is 3,449,602. Adding the omitted cells produces 5,866,685.50 and 3,514,202 respectively. If all those cost categories were contractually eligible for the unchanged 5% fee, the fee difference would be 7,930, and the unrounded net fee after 227,000 prior payments would move from 58,404.275 to 66,334.275. This is a conditional arithmetic illustration, not a claim that the owner owes this amount. Actual signed fee basis, duplicates, rounding, tax, credits and payment attribution must be verified. Do not migrate the sheet formula as the business rule.

## 3. Money and obligations: event classification before financial effect

Keep direction, legal entity, party, actual payer/recipient, source of funds, project/site and contract allocation, amount/currency, external reference, event date and recorded date. Use an accounting date controlled by the financial owner. Do not ask clerks to choose a debit/credit account for ordinary tasks. The accountant configures semantic mappings and exceptional treatment; uncertainty is visible, not silently treated as a default.

| Business event | Operational treatment | Canonical financial consequence (conditional on valid owner policy) |
|---|---|---|
| Owner pays company before work | Receipt and allocation to project(s); display available funding, not earned revenue | Payments actual receipt; Subledger customer advance/credit or applicable contract liability treatment; Ledger posts semantic fact. |
| Owner pays against issued bill | Receipt matched partly or fully to obligation | Payments + Subledger application; no second invoice or cost. |
| Company issues advance to subcontractor | Show amount advanced, remaining recoverable, contract recovery policy | Actual payment plus supplier advance/application; not immediately a cost of completed work. |
| Company gives employee site cash | Employee custody and permitted project purpose | Expenses advance and actual Payments disbursement; not expense merely because cash left treasury. |
| Employee buys on personal funds | Record actual payer, source cost and amount owed to employee if valid | Expenses reimbursement or canonical procurement/stock cost plus employee obligation/settlement as applicable. Reimbursement is not a second cost. |
| Employee pays a supplier invoice from site advance | Select existing invoice and amount; do not recreate purchase | Custody reduction + AP settlement via approved owner contract. Verify exact integration; do not double count expense or create second treasury payout. |
| Owner pays contractor/supplier directly | Record external evidence, payer, recipient, obligation, amount and project | For a contractor-owned liability, legally valid third-party settlement/offset or funding treatment; for owner's own liability, an informational managed-cost fact. Neither creates fake company cash. |
| Contractor pays own vendor | Record actual payout and application | Payments/Subledger, no extra project cost if invoice/consumption was already recognized. |
| Cheque delivered, bank transfer pending | Track instrument/confirmation using Payments/Banking policy | Not automatically cleared money; distinguish actual receipt, in-transit, cleared, returned. |
| Owner directly supplies materials | Capture ownership, custody, quantity and consumption | Inventory owner policy must distinguish company-owned from free-issued/third-party goods; no fictitious supplier bill or cost. |
| Deposit returned or payment reversed | Link original; preserve direction, remaining applications and evidence | Authorized reversal/refund from financial owner; reconcile advances, retention and project allocations. |

### 3.1 One receipt, many sites

Example (synthetic split based on sample pattern): one verified receipt 250,000; allocate 50,000 to Site A, 180,000 to Site B; 20,000 remains unallocated. The original receipt still equals 250,000, company cash increases once by that amount, and allocation is a separate operational dimension from AR settlement. Allocations sum to no more than the source; do not force all money to a site if unknown. Prevent two clerks allocating the same remainder concurrently. Reallocation is versioned/reversed with audit and never creates more money. Multiple legal entities or different currencies require explicit intercompany/FX treatment; never silently distribute a receipt across legal books. Report unallocated funds as a visible balance. Customer advance, unallocated project funding and unapplied AR credit are different concepts even if amounts coincide.

### 3.2 Site custody and replenishment

Example: company issues 20,000 to an engineer; 7,000 valid site expense; 9,000 paid against an existing supplier invoice; 2,000 returned to treasury. Remaining custody = 2,000. If supplier invoice 9,000 already counted as project cost, settlement adds no cost. Company cash effect = -18,000 net across issuance and return, not -34,000. Separate known actual costs, goods acquired but not yet used, and cash under custody. Show remaining balance and site breakdown. Permit one custodian across several sites with explicit allocations; project transfer of responsibility is not cash receipt. Support repeat funding without creating a new employee identity, and reconcile per currency and custodian. Return or close only against actual remaining balance. If a custodian spent beyond funds, record eligible personal outlay as a distinct reimbursement obligation; do not hide it with negative custody or fabricated advance. Missing documentation can follow the existing permitted declaration/exception path. Routine eligible spending should be entered and finalized directly if authorized, not wait for an invented sign-off.

### 3.3 Owner direct payment: two materially different cases

**Principal contractor case (illustrative, tax excluded):** contractor owes subcontractor 245,000, and owner owes contractor at least 245,000 under an existing enforceable obligation. If authorized three-party evidence and contract permit offset, reduce the contractor's payable and receivable by 245,000 using the approved financial settlement mechanism; no company cash movement, no additional project cost, no new revenue. If owner payment represents funding/advance instead, legal settlement treatment differs. Do not force cross-party netting through a same-party application API. Split, disputed or excess payments remain unapplied or unresolved according to approved accounting rules. A direct payment with no matched obligation may be recorded as evidence; posting requires appropriate semantic support and legal basis.

**Management/agent case:** the owner contracts with and owes the supplier directly, and pays 245,000 directly. Record it as managed project spend (with owner evidence and party scope) if relevant to the statement/fee basis, not as contractor cash, AP or revenue. Contractor's own fee and any independently reimbursable obligations follow their commercial terms. A contract description 'management fee' does not alone establish agency status; determine responsibilities, control and accounting policy with qualified finance/legal review. If money entrusted to the contractor is involved, custody/agency clearing must be evaluated separately. Do not blend managed costs into contractor GL cost totals. Owner and subcontractor need no TODIR account.

## 4. Management fees, reimbursements and cost-plus contracts

Support contract-level or scoped pricing rules: fixed fee, eligible actual cost × agreed percentage, unit-rate service, mixed. Maintain explicit eligible source categories and exclusions, contractual effective date/version, source currency and base currency snapshot, taxes/discounts/credit treatment, cap/minimum if agreed and supported, rounding and approval/certification facts. A payment is not eligible cost by default; no fee on its own fee or on duplicate payment rows. Do not require user to export expense lines to calculate percentage. Show a source-linked calculation preview, included/excluded costs and reason, editable policy only by authorized user. Freeze billed fee basis; later cost correction produces delta/credit through owner contracts, not destructive recomputation of issued invoice. No arbitrary script or custom financial formula execution.

**Synthetic scenario:** materials consumed 120,000 + subcontract certified eligible cost 80,000 + eligible site expense 10,000 = 210,000; excluded refundable tax 5,000 and unrelated head-office spend 8,000; fee 5% = 10,500. Prior collected fee 4,000 is not a reduction of eligible cost; assuming fee is fully billed and receipt validly applied, balance 6,500. A later 10,000 eligible cost reversal reduces fee by 500 under unchanged contractual policy. If already billed, use approved correction flow; no duplicate cost fact or second receipt. Principal gross reimbursable contract and agent fee-only scenario must be separately tested. UI labels should say `تكاليف تدخل في حساب أتعاب المكتب` and `أتعاب مستحقة` rather than forcing an accountant's terminology on a site clerk. Gross/net revenue reporting follows applicable accounting policy, not the fee preview.

## 5. Certificates and deductions — one commercial calculator, separate upstream/downstream truth

A certificate (مستخلص) values work under a specific contract and revision; its issuance/certification, invoice, open item and actual settlement are different facts. Upstream owner certificate and downstream subcontract certificate may recognize different quantities, periods, rates and deductions. Never gate all subcontract payment on owner collection unless contract lawfully requires it. Recording an externally signed certificate should be a short direct path. Support entry of current quantities or cumulative quantities, show previous authorized amount read-only, derive delta, display unit/rate, percentage and approved variation effects. Manual overrides require applicable permission, reason and preserved snapshot; never enter the previous totals by hand in ordinary work. A current negative delta is an explained correction, not a hidden edit of past work. Use distinct calculation/settlement lines rather than one anonymous 'discount'.

| Element | Meaning and boundary |
|---|---|
| Original contract + signed changes | Current priced commercial scope; disputed/unapproved variations separately visible. |
| Physical reported work | Can exceed contract or certification; not automatic liability/revenue. |
| Cumulative certified value | Contract-defined valuation of work and eligible materials if allowed. Prior snapshot immutable. |
| Current certificate gross | Current cumulative certified value less previous certified gross, after explicit corrections; not previous cash paid. |
| Advance recovery | Reduces recoverable advance via canonical application, bounded by remaining advance; not expense or ordinary discount. |
| Retention/holdback | Contractual withheld amount with cap, due/release conditions and separate outstanding balance; not a lost cost or sales discount. |
| Material charge/recovery | Only when contract requires and evidence matches; distinguish free issue, consumption cost and recoverable charge. |
| Penalty, disputed deduction, tax withholding | Distinct type, basis, evidence and policy. Do not implement a universal negative invoice line or assume recoverable tax. |
| Tax and statutory document amount | Owned by Tax/Invoicing under effective country policy. Net payment is not automatically invoice taxable base. |
| Prior certified, prior invoiced, prior paid | Independently tracked. Never subtract prior certified and prior payments from the same gross without specifying a valid distinct settlement calculation. |
| Current cash due | Contract-specific settlement amount after applicable deductions and valid credits; current plus earlier unpaid is separate. |
| Release of retained amount | Independent due/release event, linked to withheld balance; no second measurement, cost or revenue by default. |

### 5.1 Golden reconciliation: three certificates and final retention release

Synthetic amounts in EGP, excluding tax/FX and assuming valid commercial and financial mappings; 300,000 contract, 60,000 advance actually paid, recovery 20% of each incremental gross, retention 5%, no other deductions, caps as stated. This example is a deterministic commercial/settlement oracle, NOT the statutory invoice base or a universal journal template.

| Metric | Certificate 1 | Certificate 2 | Certificate 3 | Total |
|---|---:|---:|---:|---:|
| Cumulative certified | 100,000 | 250,000 | 300,000 | 300,000 final |
| Current gross | 100,000 | 150,000 | 50,000 | 300,000 |
| Advance recovery | 20,000 | 30,000 | 10,000 | 60,000 |
| Retention this period | 5,000 | 7,500 | 2,500 | 15,000 |
| Current payable | 75,000 | 112,500 | 37,500 | 225,000 |
| Remaining advance | 40,000 | 10,000 | 0 | 0 final |
| Cumulative retention | 5,000 | 12,500 | 15,000 | 15,000 final |

If only 50,000 of certificate 1 was actually paid, 25,000 is still due; after certificate 2, before further payments, currently payable is 137,500 (25,000 prior + 112,500 current), not 112,500 and not 250,000 minus all previous bank movements. With all current dues eventually settled, cash total is advance 60,000 + 225,000 = 285,000; valid retention release of 15,000 brings total to 300,000. Releasing 15,000 cannot create another 15,000 of work/cost. Separate upstream receivable and downstream payable examples, reversals after partially paid claims and partial retention releases. Test retention cap, recovery cap, valid remeasurement beyond original quantity, precision, signed correction after prior payment and a zero-net certificate. Financial effects may require partial reversal/reapplication under owner rules; preserve previous invoices and audit trail. If net is negative, explain whether credit/recovery or dispute; do not create an impossible negative cash payout. Do not block capture of an actual disputed claim.

### 5.2 Materials on site and deductions

Some contracts allow stored materials to be certified before installation; others do not. Explicit term and evidence needed, including ownership and insured custody as appropriate. Moving 20,000 previously certified stored materials into installed work must not produce another 20,000 certification merely from reclassification. Inventory receipt is not necessarily contract entitlement or cost of work. For chargeable free-issued material, separate actual issue/return/waste and contractual recovery from bill calculation; never treat supplier delivery plus inventory consumption plus subcontract payment as three project costs. For each deduction maintain independent remaining amount, source, allocation and correction. Unknown deduction type remains unresolved evidence rather than guessed GL mapping. No unconditional materials-on-site rule for all trades.

## 6. Project cost control: reconcile cost, commitment, cash, forecast

| Cost family | Authoritative input and anti-duplication rule |
|---|---|
| Purchased goods and site materials | Inventory issue/valuation when that is the relevant cost basis; supplier bill/open item/payment must not re-count the same stock value. Direct expensed nonstock procurement follows the appropriate owner. Receipt, issue, return, intersite transfer and value correction have distinct effects. |
| Subcontract works | Contract/PO commitment, then certified/posted actual according to configured finance recognition; supplier invoice reconciliation releases matching commitment once. Advance, retention and payment timing do not change gross work cost merely because cash changed. |
| Own labor | Existing HR/Payroll/Projects time and costing; distinguish operational standard cost, actual payroll allocation and variance. Never sum both as separate costs. External day labor may be vendor/service expense rather than employee payroll. |
| Equipment | Hired time/rate or invoice actual; own equipment use cost from approved internal cost rate/allocation and finance policy. No additional expense for both full asset purchase and depreciation/use. Distinguish usage allocation from GL recognition. |
| Site overhead | Expense or supplier service by project/work scope; rent, security, fuel, transport, small tools. Allocate once with traceable basis. |
| Shared overhead | Explicit policy (direct hours, usage, agreed driver), version, denominator and residual; distinguish management allocations from statutory entries. No arbitrary allocation when driver missing. |
| Owner-owned managed spend | Separate reporting measure. Not contractor-owned cost solely because included in owner statement or fee base. |
| Corrections and credits | Owner module correction; Projects receives linked signed delta, no destructive history or duplicate source. |

Use existing Projects work nodes, cost categories, budgets/versions, cost facts, commitments and EAC forecast. Confirm work-package/contract references can be added without duplicate ownership. Actual cost and open commitment only include distinct exposures. Forecast explicitly indicates whether ETC includes open commitments; never add both if overlapping. A cash payment may be split across projects, while the underlying cost allocation may differ. Reconcile both. On synthetic case: budget 300,000; actual 100,000; outstanding commitments 120,000; additional uncommitted ETC 50,000 -> EAC 270,000, forecast budget surplus 30,000. If ETC is 170,000 inclusive of commitments -> same EAC, not 390,000. Expected commercial margin must use current expected contract consideration minus expected cost for comparable scope. It is not a substitute for recognized accounting profit. Show freshness, pending integration facts, exceptions and unmatched allocation separately.

**Recognition boundary:** IFRS 15 addresses performance obligations and timing of revenue, not simply payments or invoices [S1]; IAS 2 describes inventory cost and expense recognition [S2]. IAS 11 is superseded by IFRS 15 [S3]. Applicable local accounting framework, contract control, principal/agent analysis, performance measurement, contract assets/liabilities, expense recognition, advances, retention classification and taxes need qualified accounting validation. Do not automatically capitalize all cost or treat all work-in-progress as a manufacturing WIP account. Determine whether existing Ledger/Accounting can represent required contract accounting; do not silently advertise full construction revenue-recognition automation. In a launch that requires it, signed finance examples and supported owner contract are prerequisites to shipping that claim.

## 7. UX research: tasks, not financial module names

Use existing permission-driven navigation and shared components. Proposed task labels and flows are Arabic-market-first. No general approval engine or second project/cash system. Every routine action has one focused entry surface, one clear primary action, a readable confirmation, and access to source details where authorized. Existing users can also reach their normal owner-module task. Only authorized information appears; role presets do not grant extra permission. Keep project context visible and changeable within scope. No user needs to choose Ledger/Subledger, source event, debit/credit or idempotency key. Standard defaults must be valid and visible; never fabricate unknown amounts or prices.

| User task | Minimum useful questions | System behavior and result |
|---|---|---|
| `استلمت دفعة من العميل` | Project(s), customer, amount, actual date, received into which cash/bank account, optional reference and allocation | Receipt once; apply to known outstanding item or show remaining unapplied amount; preview split; success shows amount allocated and unallocated. |
| `المالك دفع لحد تاني` | Project, actual payer/recipient, amount, date, known bill/contract, supporting note | Show `دفع خارجي — لم يدخل خزينة الشركة`; if legal settlement known and supported, apply; otherwise save evidence with precise missing decision. |
| `صرفت مبلغ للموقع` | Site, expense type, amount, date, who paid/from which custody, optional supplier/evidence | Existing expense or procurement path by economic substance, not two costs. If supplier bill exists offer settlement instead. Show remaining custody if relevant. |
| `استلمت عهدة / صرفت من عهدتي` | Custodian, source or chosen open advance, amount, purpose; default actual site/date | Issue/settle existing advance, derive remaining balance, show whether saved or effected. No mandatory report for each small expense unless existing policy requires it. |
| `سجل تشغيل معدة / عمالة` | Site/work, resource or supplier, quantity/time/unit, rate if known, date | Compute total; connect contract/invoice/expense; avoid inventing employee records or payroll. Missing price can be reported as unresolved. |
| `مستخلص مقاول / مستخلص عميل` | Select contract, date/period, enter current or cumulative quantities, optional signed evidence | Preload agreed terms, prior figures, automatic calculation; show gross, recoveries, retention, taxes via owner, current and outstanding dues separately. Save existing certified document directly when allowed. |
| `صرف خامات لمقاول / مرتجع` | Site, existing stock, quantity, party and custody/contract context | Inventory canonical issue/return. Explain any negative-stock/date conflict and preserve authorized reported fact for correction. |
| `كشف حساب الموقع` | Site, period, currency, optional categories | Source-linked read model, no manual totals; show cost, obligations, financing, cash and fee independently. |

### 7.1 Prototype: direct site expense

A focused modal or dedicated mobile route: preselected project and today (editable actual occurrence date); 'دفعت من' options عهدتي / خزينة الشركة (if authorized) / من حسابي الشخصي / المالك دفع مباشرة (distinct path); amount, expense/work category, recipient/description, optional receipt photo. The UI asks further fields only when economically necessary, such as existing supplier invoice match. Primary action `حفظ المصروف` for complete authorized operation; secondary `حفظ لاستكمال البيانات` if genuinely missing prerequisite. Result: `تم تسجيل 1,500 جنيه — المتبقي من عهدتك 8,500 جنيه` only when effect actually occurred. If not posted, show `تم حفظ الواقعة — تحتاج تحديد مصدر الدفع` and exact next action/owner. No misleading success. Keep form input after retry; disable duplicate submit; deterministic request key behind UI. Recent valid categories, type-ahead, multi-line paste with preview, keyboard/tab navigation, mobile touch targets, accessible error messages and RTL. Do not require the user to visit multiple modules or approve their own record unnecessarily.

### 7.2 Exceptions without bureaucracy

Allowed direct operation -> validate -> perform owner action -> confirmed result. Missing evidence/context -> authorized draft/observation -> correct via existing task mechanism -> complete once. Do not force review of every item. Unauthorized operation -> fail closed; do not store cross-tenant references. Closed period -> preserve actual date and route to finance's approved correction policy, never silently backdate. External signed record -> capture existing evidence, not fake a new approval. Duplicate invoice/payment reference -> offer to link existing; exact retries return original; conflicting payload requires resolution. Pending facts are visible with responsibility, reason, age and next action; avoid unowned backlog. Distinguish reported, financial effect pending, posted, settled, and corrected in plain Arabic. The future technical pack must choose whether existing drafts suffice; add only missing capture capability, not a generic workflow platform. Offline scope remains feasibility item for safe drafts, not offline finance posting.

## 8. Reports: what the owner needs without Excel

- **Site account statement:** Opening reconciled balances, work/cost detail by trade and work package, supplier/subcontract obligations, owner funding and direct owner-paid amounts, company spend, custody, payments and fee calculations. Distinguish project managed spend and contractor-owned spend; provide reconciled totals by period, source links, corrections and cutoff. No one ambiguous 'صادر/وارد' total.
- **Customer/contract statement:** original/revised contract, physical vs certified, issued bills/credits, advance and recovery, retention due/not due, due/overdue amounts, payment applications and disputed claims. Use Subledger for authoritative financial balance.
- **Subcontractor statement:** independent contract, certified work, deducted/released amounts, advance balance, materials charge/return, AP and payments, final account. Read only relevant counterparties. Printable summary shareable outside TODIR.
- **Custody view:** amount issued, settled via expense, applied to supplier bill, returned, balance by custodian/site, missing receipts and aged unresolved items.
- **Portfolio:** budget, actual, commitments, forecast, commercial margin estimate, recognized P&L where supported, cash/funding, due receivables/payables, retained amounts, concentration, exceptions. Multi-currency conversion basis and as-of timestamp explicit. Drill from every amount to owner source. Export is for analysis/sharing, not mandatory operations. PDF/Excel statement and contract output design deferred to detailed UX pack; no new reporting engine.

## 9. Targeted code reconciliation at pinned commit

These are inspected source seams; not proof of full runtime availability. Do not invent endpoint support or change ownership. Research 05 must inspect repository/SQL/API/permissions/UI/real-stack evidence for each gap before selecting implementation.

| Source path and observed symbol | Reuse candidate | Gap/decision still needed |
|---|---|---|
| `backend/Modules/Expenses/Services/ExpenseService.cs` L83–90, L104, L117: create/issue/apply/return advance, write-off, employee repayment, reimbursement | Existing employee custody and reimbursement | Verify apply targets, owner-funded custody, project split, supplier AP settlement and supported direct flow. No blanket write-off for unreconciled cash. |
| `backend/Modules/Payments/Services/BusinessAdvancePaymentCapability.cs` L10ff: creates canonical payment draft with `ExpensesAdvance` context | Reuse actual company advance disbursement | Check transaction/finalization semantics; do not call this for external owner cash. |
| `backend/Modules/Payments/Services/PaymentsService.cs` L36, L49, L130, L158, L246, L432: receipt, transfer, draft, reversal, cheque query | Canonical cash and bank flows | Inspect payment allocation, external settlement mechanism, currencies and retries; no claim it supports third-party non-cash settlement from these methods. |
| `backend/Modules/Subledger/Services/SubledgerService.cs` L75–110, L133, L202, L481: credits, advances, applications, preview, reversal, settlement summary | Canonical AR/AP, advance application | Inspect same-party/currency constraints; retained not-yet-due amounts, offset, material charge, tax-withholding and retention release semantics need explicit design. No forced use of ordinary application if invalid. |
| `backend/Modules/Projects/DTOs/ProjectContracts.cs` L28–46: forecasts, source cost facts, commitments, billing rule, charges and financial summary | Existing project cost/forecast/billing model | Verify multi-contract, fee-basis, work-node allocation and certified-value separation. Fields alone do not prove supported behavior. |
| `backend/Modules/Projects/Services/ProjectService.cs` L47–89, L109–142: cost ingress, commitment, summary, billing charge and invoice request, supplier invoice actual/correction | Projects integration and authoritative cost projection | Define single eligible-billing route per certificate, no duplicate Project charge + Construction invoice; ensure contractor-owned vs owner-managed spend and inventory/procurement valuation reconciliation. |
| `backend/Modules/Invoicing/Services/InvoicingService.cs` L57–112, L305: source creation/finalization, correction | Legal financial document owner | Inspect source contract, tax timing, retention/recovery presentation and schedule/open item derivation. Construction cannot directly post legal invoices. |
| Module 23 Projects Pack §§685–687 | Explicit future certificate/retention/subcontract seam | Construction owns sector-specific valuation/evidence; Purchasing owns commercial subcontract PO/commitment; Projects owns project cost/scope dimensions. Finalize contract projection and dependencies, not duplicate commercial obligation. |

Ledger/Accounting and Tax remain owners; this increment did not inspect all their posting rules. Proposed integration must carry source identity, legal entity, currency, work dimension, effective date, actor, stable idempotency and correlation. Owner command authorization must cover each effect. Prefer existing coordinated transaction when feasible; where asynchronous, existing outbox/inbox, durable progress and retry/reconciliation. UI must not mark full success if only one effect succeeded. No direct schema access, no extra accounting service, no duplicated financial posting or independent financial balances in Construction. Sector projection is rebuildable and reconciled to source. Existing module dependency DAG, entitlements and data isolation remain.

## 10. Competitor and regulatory research — lessons, not feature-copying

Public documentation accessed 2026-12-13; no runtime competitor evaluation, quantified UX comparison, or claim of superiority. The following observations are design inputs.

| Reference | Documented pattern | TODIR implication |
|---|---|---|
| Procore [S4–S6] | Administrator can record subcontract invoice on behalf of external contact; work/materials current and prior values, retention and release | Keep cumulative evidence and independent release; permit internal entry without external subscription. Simplify routine screen. |
| Oracle [S7–S9] | Commitment-based payment applications, contractual advance recoupment/retention limits, retention independent of full project cost | Separate valuation, payment terms and actual cost; caps are contract-specific, not hard-coded percentages. Do not impose enterprise process on small firms. |
| Daftra [S10–S13] | Contract certificates with recovery plans; closure/retention settlement; employee advance settlement including existing supplier bill | Benchmark Arabic vocabulary and one-task custody/AP settlement; avoid excessive navigation or generic journal entry. Validate TODIR policies before supporting similar flows. |
| Egyptian Tax Authority [S14] | 27 Oct 2025 announcement of guidance under Law 157/2025; distinguishes general/subcontractors, old/new contracts, electronic invoices/receipts, advances, withholding and government cases | Egypt is a proposed launch context, not assumed universal. Country/effective-date rules must be verified and owned by Tax/Invoicing; old workbook tax conventions cannot be treated as law. Obtain full guide and effective rules, accountant/legal sign-off and golden vectors before implementation of affected regulated posting. |
| IFRS Foundation [S1–S3] | Revenue recognition and cost/stock measurement depend on accounting rules rather than cash timing | Validate applicable accounting framework and contract conditions; distinguish operational statement and statutory reporting. |

**Legal boundary:** this study read the ETA HTML announcement, not a full legal audit or the linked PDF guide. No tax percentage, transition date, withholding formula or statutory invoice rule is locked here. Later research must examine effective legislation, amendments, official guide, case-specific eligibility and tax tests for material-only, labor-only, combined works, advances, subcontracting, direct payments, government contracts, reversals and transitional contracts. General accounting concepts are not a substitute for Egyptian legal/accounting requirements. Do not make a tax field configurable by unqualified clerk as a way around correct policy.

## 11. Acceptance fixtures and evidence required in final pack

Synthetic bounded scenarios for repeatable evaluation, not executed tests. Each must validate authorized direct task, data persistence, no duplicate effect after retry, reconciliation, correction, role isolation and source-linked report. User-facing journey should require no external operational Excel file. No arbitrary massive-data stress gate.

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

Human UX target: ordinary known-site expense entry 30–60 seconds as previously proposed, measure rather than assert. Ask typical Arabic-speaking employees to complete real tasks without accounting vocabulary, repeated entry, or help; include mobile and keyboard. Record task completion, time, error recovery, number of user steps, comprehension of pending vs posted, no shadow Excel, and reconciliation. Test with anonymized comparable competitor scenarios if access permits. Do not claim superior UX until observed. Existing controls remain, focused integration tests and human acceptance are both required. Financial golden vectors must also be reviewed by appropriate finance specialist.

## 12. Decisions, remaining research and handoff

**Proposed to carry into Research 04:** direct authorized operation by default; site contextual task navigation; one capture of money/work/cost facts; existing approvals only where required; user-visible funding/custody/fee/certificate summaries; explicit external-payment distinction; independent customer/subcontract certificates; original source and correction links; no mandatory external portal. Screen design should prioritize actual daily jobs first, then optional formal paperwork. In Research 04 design task-by-task interaction, direct flow, exception flow, data defaults, Arabic labels, desktop/mobile, bulk paste/import preview, printed statements, permission-sensitive visibility and prototype usability script. Avoid a second UX architecture. Research 05 must verify exact code gaps and owner contracts before finalizing data schema/state machine. Real Estate Development research follows; only shared verified needs justify Industry Foundation scope.

**Still unresolved before implementation:** exact third-party settlement support and legal classification; supplier-bill settlement from employee custody; ownership/free-issued materials; tax and revenue-recognition golden vectors; retained due schedule and advance recovery mappings; principal versus agent policy; detailed multi-contract/work package source mapping; date/FX/rounding; imported opening reconciliations; representative interviews with general contractor, specialist contractor, small owner-managed firm and contractor accountant. These are specific tasks for future research/design, not blockers requiring the Product Owner to answer each now. The final design must resolve or explicitly narrow any unsupported regulated path before authorization. No production readiness claim. No code, repository or uploaded workbook changes made in this increment. No tests or interviews run; targeted source inspection and arithmetic illustrations only. Retain research internally; consolidate conclusions into canonical pack rather than require coding agent to reconcile competing files.

## Source register

Internal: predecessor Markdown files named above; archived workbook locators in §2; repository sources at pinned SHA: https://github.com/ahmedAbdelal96/todir-erp/tree/ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938 ; Projects pack §§685–687, existing navigation and ownership governance. All external sources accessed 2026-12-13; official/vendor documentation, not independent field validation.

- S1 IFRS 15: https://www.ifrs.org/issued-standards/list-of-standards/ifrs-15-revenue-from-contracts-with-customers/
- S2 IAS 2: https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/
- S3 IAS 11 supersession: https://www.ifrs.org/issued-standards/list-of-standards/ias-11-construction-contracts/
- S4 Procore on-behalf invoice: https://v2.support.procore.com/product-manuals/invoicing-project/tutorials/create-an-invoice-on-behalf-of-an-invoice-contact/
- S5 Procore retention: https://support.procore.com/products/online/user-guide/project-level/progress-billings/tutorials/set-retainage-on-a-subcontractor-invoice-as-an-invoice-administrator-in-the-progress-billings-tool
- S6 Procore retention release: https://support.procore.com/products/online/user-guide/project-level/progress-billings/tutorials/create-an-invoice-for-release-of-retainage
- S7 Oracle Unifier payment applications: https://docs.oracle.com/en/industries/construction-engineering/primavera-unifier/26/accelerator-user/paymentapplicationbusinessprocess-10296630a.html
- S8 Oracle Purchasing advance/retention: https://docs.oracle.com/cd/E18727_01/doc.121/e13410/T446883T471025.htm
- S9 Oracle Project Costing retention: https://docs.oracle.com/cd/E26401_01/doc.122/e48918/T188094T188102.htm
- S10 Daftra contract certificate: https://docs.daftra.com/user_manual/دليل-شرح-كيفية-إنشاء-مستخلص-جديد/
- S11 Daftra contract lifecycle/retention: https://docs.daftra.com/user_manual/دليل-متابعة-عقد-المقاولات-من-الإصدار-ح/
- S12 Daftra employee custody: https://docs.daftra.com/user_manual/دليل-شامل-لدورة-عهد-الموظفين/
- S13 Daftra supplier bill from employee custody: https://docs.daftra.com/user_manual/كيفية-تسوية-عهدة-موظف-بسداد-فاتورة-مورد/
- S14 Egyptian Tax Authority official announcement, 27 Oct 2025: https://portal.eta.gov.eg/ar/news/mslht-aldrayb-almsryh-tsdr-dlylana-twdyhyana-shamlaan-lkhdmat-almqawlat-wamal-altshyyd-walbna

**Status: RESEARCH 03 DRAFT DELIVERED — detailed UX, full owner-contract gap analysis and legally validated finance design remain open.**
