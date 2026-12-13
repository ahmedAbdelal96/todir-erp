# TODIR Real Estate Development — Operational UX Design

**Research 04 | v1.0 | 2026-12-13 | Design research — not implementation authorization**

Repository baseline: `ahmedAbdelal96/todir-erp`, `dev` at `c774051b2234ca4f6afdaa205c484c1222f011e3` (2026-12-13 17:32:22 UTC). This is a newer baseline than RE02/RE03 (`4e408d24645bb21dba81b5c72b3cee29c3ea6fa3`). Source-level inspection is limited to the listed files; no browser, database, test suite, customer interviews, or implementation was executed. No repository modifications. All layouts below are behavioral specifications, not approved pixel designs or claims of existing support. All example currency amounts are synthetic EGP fixtures; UI currency must be authoritative, not hardcoded.

## 0. Executive decisions and status

Build the workflow around the employee's task, not the module boundaries or an ideal sequence of paperwork. Maintain one native TODIR shell, design system, navigation and permissions. The new sector owns property-specific rights, offers, reservations, signed commercial obligations, amendments, commission eligibility and handover evidence. Existing owners retain actual receipts, banking evidence, subledger, invoices, taxation, project costs, planning, journals, HR and support. A user may enter a task from a unit, customer, contract, worklist or task search; each entry reaches the same authoritative function. No duplicated receipt page, customer registry, accounting subsystem, project register, stock model or permission engine.

A completed routine authorized operation must not require an unnecessary approval or a visit to the accountant's screen. Recording real events out of order is supported: capture an actual receipt before allocation, a signed contract without fictitious quote, keys delivered before clearance, returned paper cheque, unresolved historical balance. Capture is not legal activation, payment completion, bank clearance, revenue, ownership transfer or approval. Preserve the actual facts and show the precise remaining owner action; never offer a generic bypass or accumulate a permanent shadow ledger of unresolved transactions. Financial/legal gates RE-F1–F7 from RE03 remain open; the affected mutation must not be implemented by guessing. This research refines UX, not accounting policy.

The priority is fast familiar daily entry, compact readable records, bulk operations for office staff, truthful outcomes, safe correction and verified recovery. Excel remains a supported import/export format, not an operational dependency for an in-scope journey. Small developers and large multi-branch teams use the same routes and components with scoped permissions and volume-appropriate filters. Construction stays optional for outsourced projects. No universal workflow builder, mortgage origination, rental or community management, advanced securitization engine, 3D map, dedicated mobile application or persistent offline posting is added by this document.

## 1. Reopened evidence, precedence, and project governance

Read from the actual supplied files for this research: RE01 `TODIR_REAL_ESTATE_DEVELOPMENT_FIELD_REALITY_AND_UX_RESEARCH_01.md` §§6,10–11; RE02 `TODIR_REAL_ESTATE_DEVELOPMENT_UNIT_INVENTORY_SALES_CONTRACTS_AND_CUSTOMER_LIFECYCLE_RESEARCH_02.md` §§9–13; RE03 `TODIR_REAL_ESTATE_DEVELOPMENT_FINANCIAL_OPERATIONS_COLLECTIONS_AND_DEVELOPMENT_COSTING_RESEARCH_03.md` §§10–14; Master Plan v1.1 §7; Construction Operational UX Research 04 §13. Acceptance rows and task IDs were reopened and reconciled below. Previous research remains the authority for examples and open financial decisions; do not silently reclassify a hypothesis as verified field evidence. The two different multi-receipt fixtures in RE03 (F03 and F04) remain different; do not combine their denominators. No internal developer workbook, contract archive or staff observation was supplied. Contractor workbooks do not prove developer sales workflows.

Current repository governance opened at the pinned SHA (selected rules/excerpts, not a substitute for the implementing agent reading full current documents):

| ID | Source path / locator | Rule translated into this study |
|---|---|---|
| GOV01 | `AGENTS.md` L8–25,42–82,93–119; §§3.1,13 | Activate relevant skills, canonical Module Pack controls, complete end-to-end mission, context not technical IDs, separation of concerns; no false completion. |
| GOV02 | `PRODUCT_ENGINEERING_PRINCIPLES.md` §§11–13 (L255 onward) | Zero mixed view/form; Smart ComboBox and authorized Quick Create; draft safety, keyboard-first, market language and reduced cognitive burden. |
| GOV03 | `frontend/AGENTS.md` L67–78,96–148,166–200,687–735,840–872 | Single destination registry and scoped access; i18next; data freshness; design tokens; nine final gates; seven blocking product gates. |
| GOV04 | `.agents/skills/erp-frontend-architect/SKILL.md` L12–28,48–93,97–104,140–161,165–202 | Discovery Gate; profile; canonical pack; actual API; Pre-Code Card; six states; scope/freshness; real browser self-review after final change. |
| GOV05 | `.erp-frontend/profile.md` §§2–8 | Existing stack, component catalog, formatters and commands; profile is subordinate to current manuals. |
| GOV06 | `.agents/skills/erp-frontend-architect/references/ux-laws.md` Laws 1–7 | Five-second comprehension; quick versus complex forms; compact metrics; six states; canonical deep links and discoverability. |
| GOV07 | `.../references/component-architecture.md` §§1–2 | Use shared primitives, module boundaries and public contracts; no bespoke design system or Tailwind. |
| GOV08 | `.../references/arabic-rtl-i18n.md` §§1–4 | Natural Arabic market terms, bidi isolation, shared financial formatting; no literal translation. |
| GOV09 | `.../references/erp-domain-safety.md` §§1–5 | Backend decimal/tax authority; immutable posted facts; scope cache clear; idempotency/version; unknown is not zero. |
| GOV10 | `.../references/quality-gates.md` §§1–5 | Actual command evidence, inspected UI, freshness and blocking product gates. Current frontend manual's nine gates supersede shorter historical checklists. |
| GOV11 | `.../references/verticals/commercial-crm.md`; `.../references/verticals/financial-accounting.md` | Reuse CRM and financial owner concepts; reasons and corrections; canonical owner packs must be read for implementation. |
| GOV12 | `docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md` L9–15,89–98,108ff | Permission-driven task routes, same shell and no parallel role pages. Historical gap descriptions in this ADR are not current-code findings. |
| GOV13 | `docs/engineering/enterprise-operational-excellence/NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md` L5–32,38–44 | Durable owner-derived work and notification concepts, not universal approvals. Do not assume arbitrary sector adapters implemented. |

**Authority chain for future Agent:** explicit authorized mission and current repository governance → approved canonical Module Pack and documented owner contracts → existing implementation assessed against these rules → this research as rationale/UX trace. This draft does not override approved owner packs or authorize source edits. Resolve conflicts in the final pack, never ask an implementing agent to reconcile five competing specs. At start of coding re-open root and scoped manuals, exact canonical packs under `docs/modules/`, profile, applicable skills and references, relevant owner code, OpenAPI, seeds and tests; also backend manual/skill for any cross-layer scope and analysis skill for affected Analysis missions. Read Redis developer guide if proposing freshness/cache changes. Record actual files and lines opened, current SHA, unresolved dependencies. Frontend-only scope cannot invent missing backend behavior; combined authorized mission fixes required owner contracts at source. Apply real final gates per current manuals after last change. This research did not execute those implementation gates.

## 2. Field-oriented operational benchmark (not marketing imitation)

The following public operational guides were reopened on 2026-12-13. Vendor-authored worked examples and documentation prove a described capability or process, not how many real users follow it or its usability/performance in production. No private operator videos, live product trials or interviews were completed. Prior RE01–03 market evidence is inherited with its original confidence labels, not independently reverified wholesale here.

| Evidence | Observed described workflow | TODIR decision / rejection |
|---|---|---|
| W01 Nama developer scenario, lines 67,89–119 | Long-lived installment contracts, optional direct sale, cheque creation from plan, opening contract, separate unit cost options and transfers. | Start from actual task; generate instrument suggestions from existing rows, do not require a duplicate schedule; opening cutover; keep Projects and optional Construction. Do not copy revenue timing configuration as authority. |
| W02 Ezees ERP guide, lines 202–212,239–251 | Collect from saved contract or due list, select installments, select treasury account, link cheque; contract list and detailed drill-through. Guide also describes deleting collection entries. | Contextual owner receipt with suggestions and multi-allocation; owner correction/reversal, never delete posted facts. A cheque-linked settlement indicator is not bank clearance. Search contract number directly in the task list, no need to know separate screen. |
| W03 Cheques Egypt user guide, lines 63–119 | Reusable plan, fixed versus editable schedule, frozen instrument-linked rows, combining installments into one cheque, batch print and portfolio. Described mandatory approvals. | Reuse payment template, separate price and extras, bulk instrument entry/link, one instrument may cover several obligations with explicit mapping, no new cash from generated rows. Do not adopt mandatory review stages where TODIR policy allows direct action; never silently edit signed/instrument-linked rows. |
| W04 Aq arTab FAQ (Aqartab), lines 82–102,125–141 | Vendor claims RTL, file-based bank reconciliation, bulk cheque printing and customer/sales access from shared records. | Build bilingual existing browser experience, use Banking matching, scoped access; avoid a second portal/native app/cheque printing engine without validated requirement and existing owner seam. Claims not live verified. |

Concrete workflow hypotheses for pilot: salesperson may find units from a phone call and negotiate a plan while client waits; contract officer may receive already signed paper and a stack of cheques; collector often starts from customer number or overdue list rather than transaction number; bank staff may receive batches with partial clearance; finance reconciles legacy spreadsheets or refunds; delivery officer may record possession before an internal clearance record is available. The guides support parts of these workflows; the rest are design hypotheses from RE01–03, not observations of a named customer's employees. Test last completed normal and exception task with anonymized source evidence. Do not infer commonality of illegal fees, unauthorized release, unsupported financial recognition, or collection from former customers.

## 3. Information architecture and roles

A role is a prioritization of the same permitted destinations, not a new implementation. The primary sidebar uses existing grouping and contextual destination registry. Proposed sector task groups (not final route strings): Units & Offers; Reservations & Contracts; Collections & Statements; Commissions; Development Costs; Handover & After-sales; Setup/Migration & Portfolio where appropriate. Avoid deep nesting and mandatory overview. RE05 maps these to real registry entries or owning module links; only register actual canonical task routes with mode, permission, entitlement and lifecycle. Independent worklists have dedicated routes; record tabs may use query parameters inside the same record. Legacy `?tab=` compatibility only through governed root redirect. No URL-supplied identity as authorization. Favorites, recents, command search, shortcut and sidebar share effective-access projection. Direct URL denied safely; narrow permission-only operator must reach assigned task without unrelated parent permission.

| Person | First view and routine action | Hide or constrain |
|---|---|---|
| Sales rep | Available units → inspect → offer or hold; CRM lead context if available | Other buyer identity, cost, commission amounts, bank instruments, legal overrides |
| Sales manager | Offers, release and attribution exceptions, scoped sales performance | Finance-only postings, private buyer documents without permission |
| Contract officer | Contracts needing action, signed sale, amendments, schedule, evidence | Unauthorized finance effects; historical paper not legal activation by default |
| Collector/cashier | Due list or customer lookup → receive/allocate; pending receipts | Unit-cost, commission, full KYC, unauthorized account or refund |
| Treasury clerk | Cheques due for presentation, batches, bank evidence, discrepancies | Other legal entities/accounts; no sale rights or amendment editing |
| Accountant/cost controller | Reconcile, refunds, commissions, costs, allocations, close issues | Unapproved classification or cross-party settlement, unsafe financial overrides |
| Project manager | Project execution, committed/actual/forecast cost, readiness | Individual buyer financial data unless authorized; no forced Construction |
| Delivery officer | Ready/scheduled units, contract clearance result and checklist | Detailed collection/accounting or sensitive identity except minimum verification |
| Support agent | Customer and unit context, permitted case, warranty/defect | Full financial documents, other owners' confidential evidence |
| Owner/management | Scoped portfolio, exception/action drill-through | No broad authorization just because dashboard visible; partial data marked |
| Setup/migration operator | Dedicated staging, mapping, preview, reconcile | No automatic sale release, no fabricated historic cash or unrestricted export |

### 3.1 Entry and record composition

- Global existing shell remains unchanged: Oxford Navy header, existing legal entity/branch switcher, task search and role-aware navigation. A unit or contract entry inherits trusted workspace and selected record context. Context summary shows human names, current currency and as-of where useful. Single valid value is read-only, not a redundant selector. Only meaningful authorized alternatives shown. A project is not a branch; building/phase/land is not a warehouse.
- Default available-unit `ListPage`: compact status filter chips, up to three critical summary metrics where meaningful, search field, filters (project/phase, type, price budget, area, availability, delivery range). Search by unit code, reference, project and allowed customer context. Server-side pagination/sorting and debounce per existing law, no fetch-all. Optional building/floor board is an alternate read view over same query and filter contract, not a new register. Villas/land without floor use suitable grouping, not artificial floors. Accessible list is default if board unsuitable. No map/3D/BIM requirement. Row opens governed inspector (preserve filter, scroll, page); full unit record route only for complex longitudinal detail. No editable fields on list or inspector.
- Unit inspector: code, human location, type/area and area basis, available price/plan, independent sale availability, construction readiness and handover flags, current freshness timestamp or unavailable. Only appropriate actions (Offer, Reserve, View authorized contract) visible. Reserved by someone else shows no personal information. Never use the selected card as proof of availability; server confirms at mutation.
- Contract `RecordPage` as long-lived 360 read workspace: identity, version, unit(s), effective buyer(s), price, signed/effective state, commercial paid/due/future, real AR/open item and pending instruments separated, refund/credits and assigned rights, handover. Contextual tabs: Agreement & evidence, Schedule & revisions, Collections & cheques, Changes, Handover/Support. Restricted totals and links not rendered if permission missing. Actual owner actions open in isolated forms/routes, preserve return context. Customer 360 is existing CRM/Directory linked view or permitted projection; no second customer master.
- Due worklist: due range, customer/unit/contract search, commercial due vs billed open, cleared amounts, pending cheque coverage, overdue age, last contact and next permissible action. Rows sorted by urgency/date; filter by branch/collector, dispute, missed promise. A customer with multiple contracts may expand permitted rows; do not imply total due equals accounting receivables. Owner work derived from actual unresolved actions, not a universal approval queue. Existing My Work/Notifications only through verified adapter; no new notification engine or blanket reminder sending.
- Portfolio read-only dashboard: small ribbon (units available, net effective contracted sales, cash collected over selected period); drill to full status counts, collection due/overdue, actual open AR, instruments, restricted/assigned cash, refunds, cost and commitments, delivery. Use explicit denominators/date/currency; no large decorative charts above operational rows. A KPI links to matching authorized source filter; if no detail permission, label aggregate restriction. Owner stale/partial coverage visible.

## 4. Mandatory interaction and field contract (GOV01–11)

Use existing `ListPage`, `RecordPage`, `DocumentPage`, `WizardPage`, `SettingsPage`, `DashboardPage` where appropriate. Quick action (1–4 actual user fields) centered governed Dialog; medium (5–12) focused Dialog or isolated route; complex multi-row or 13+ fields dedicated creation/edit route. A stepper is only justified for genuine staged complex preparation (migration, signed multi-component contract), not every receipt/hold. No sidebar beside an editable list, no form inside an inspector, no simultaneous competing primary buttons. One primary action with consequence (`حجز الوحدة`, `تسجيل الدفعة`, `حفظ التعديل`); draft save or evidence-only path secondary only where legitimate. Confirmation reserved for irreversible/high-impact changes and actual policy, not ordinary navigation. Explicitly show which effects completed, pending or blocked. Focus errors to first relevant field; preserve data on retry; return to correct list context after completion.

Field categories: **I** inherited trusted scope/context; **R** required business decision/fact; **D** server-derived read-only; **C** conditional exceptional field; **X** removed/redundant/forbidden. Each R/C field has a business reason, validation and authoritative owner in the task specifications. All select master references with authorized shared `ComboBox` / `PartyPicker` / `AccountPicker`, permitted Quick Create where the referenced owner supports it. Quick Create returns actual committed reference, keeps parent draft; no arbitrary free-text IDs or quick-create customer through an unauthorized role. Free text for descriptions/reasons/notes, external reference when real, never for known entity. No default currency `EGP` in code, no invented `TenantId`, no internal enum, raw JSON, rule code, source watermark, SQL, schema, posting account selector for ordinary salesperson, or tax engine selection. Distinguish blank from zero. Money, dates, percentages, quantities, UOM and bidi use shared fields/formatters. Server owns exact decimal schedule, tax, financial totals and eligibility; preview may show labeled estimate only and cannot be authoritative command input. No duplicate customer/contract entry because user came from another screen.

**Permanent field-review protocol:** before implementation, write Pre-Code Card (section 12) for every distinct form, route, bulk editor and action; map each field to I/R/D/C/X and owner, remove redundant/technical selections, define source and version, valid overrides, localized labels/errors/help, six states, scope/freshness and proof. Every view must answer within five seconds: what am I looking at, what needs attention, what can I do? Status and next action visible without scroll traps. Keep row count and filters accessible; color never sole status signal.

## 5. Task catalogue and ownership map

Preserve RE01 task identities. Suffixes are subjourneys, not new top-level routes. RE02 T01–16 crosswalk is explicit; finance subjourneys derive from RE03 §10. All listed new/extended paths are proposed design; actual contracts, permissions and state machine freeze in RE05/Design Pack. `R` reuse existing owner with contextual entry (not guaranteed supported as-is), `E` extend owner, `N` new sector behavior, `G` gated effect under RE03.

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

## 6. Detailed journey specifications and proposed Pre-Code field inventory

Common I for all tasks: trusted session, authorized legal entity/branch when materially scoped, current record and owner reference from context, UI locale, permissions, lifecycle and current version. Inherit business date only from correct configured date/owner contract; show meaningful actual/effective/posting dates when distinct. Do not silently use UTC-derived today for local business date. D always authoritative response, not local calculation. All records and attachments have scoped access; no sensitive data in URLs. Fields below supplement common I/D/X; each conditional reason is shown only when needed.

### 6.1 RE-UX01–02 — Development setup, release, search

Setup route: existing Project selectable if already registered, or permitted creation via Projects owner (I if known). R: development display name/code (unique business identity), project link or approved setup path, unit code and type, commercial right extent, area and area basis where relevant, unit grouping (phase/building/floor only if applicable). C: parcel reference, garage/ancillary bundle, survey evidence, external legacy identity, release authority and effective date; ask only for applicable property and policy. D: counts, duplicates, hierarchy path, overlapping rights, actual release eligibility. X: forced floor for land/villa, quantity in Inventory, warehouse, mandatory construction enrollment, unrelated ledger accounts. Bulk setup isolated grid, row source reference, preview duplicate and overlaps, commit valid bounded batch if supported; record failed rows without creating duplicates. No automatic release on import. Direct authorized release only with verified prerequisites; evidence-only draft when missing. Separate remeasurement from signed terms. Existing unit identity remains stable after code/name change. Split/merge must validate all linked rights, signed contracts and active holds; blocked if unresolved. Do not implement physical edits as silent commercial rewrites.

Search default shows current permitted marketable units, quick filters budget/area/type/delivery and price plan. D: available/released/on hold/reserved/sold/withdrawn (exact codes freeze later); readiness/possession separate. Use available count as filter not sales total. Unit inspector shows price source/effective date; no stale price promise. When not available, offer refresh/alternative filtered units, never reveal competitor buyer. Accessible table even when board chosen; no dependence on color. Owner read version and server time from source, conflict check at reserve. Example RE2-A02/A05 overlapping building/right or bundle with held garage: one all-or-nothing result, no partial sale. RE2-A04 survey changes measured area, signed area frozen pending amendment. RE2-A03 unreleased unit cannot become marketable merely by entry.

### 6.2 RE-UX03 — Offer comparison, long payment plans

Open from unit or existing CRM opportunity; I unit/selected party where authorized. R: choose commercial plan or allowed cash offer, price version/date when no single valid default, customer only if actual personalized offer. C: authorized negotiated price/discount and reason, special first/delivery/maintenance component, custom schedule, validity and eligible bundle; show only if actual variation. D: authoritative price, down payment, installment amounts/dates, separate included vs extra fees, conditional dates, cash alternative, total and rounding residual; effective/version date and expire date. X: manually calculate totals, technical tax/ledger selection, re-enter unit area or customer. Compare up to meaningful alternatives side-by-side as read result within focused form, not simultaneous editable registers. No hold or payment on offer; sharing/printing only authorized frozen preview with timestamp and no fake signature.

Complex document layout: header (unit + price + customer), compact three numbers (price, due at signing, additional charges), plan template selector then exact server preview table; explicit `تعديل خطة السداد` reveals custom schedule when permitted. Reusable plan stages can have multiple intervals and conditional due dates. Row columns: payment label/component, amount or approved basis, due date/condition, included-in-price flag derived from authorized terms; not a generic formula builder. Existing rows read-only after sign/used instrument; edit through amendment. Highlight unsummed residual, duplicate/incompatible dates according to rule, invalid total, stale price; do not mark valid by client arithmetic. Example 100,000/3 rows exact 100,000 under owner rounding, disclose final residual; price 1.2m plus maintenance60k shown separately. Signed terms unaffected by list price update; refreshed expired offer uses new version, not silent override. Server preview token/version checked at commit. Print/readback shows actual offer version, validity, price and component/date assumptions, not a contract.

### 6.3 RE-UX04a/b — Real booking, EOI, receipt before selection

Entry A (interest only): R customer or existing lead, actual request/interest date, preferred unit or project only if known, actual channel. C broker attribution evidence, preferences, existing receipt link or `استلام دفعة` owner shortcut, actual payer where different. D no allocated unit yet, actual receipt status from owner. X fake placeholder unit, invented lead, fake cleared amount or required portal account. One receipt linked once; if money reported by broker without verified recipient, preserve report as evidence, show `تم تسجيل الإفادة — لم يؤكد التحصيل`. Not cash or settled. Customer not forced to select a unit.

Entry B (reserve specific right): I selected unit/bundle, price/offer and authenticated role. R buyer (select existing or allowed Quick Create if not in context), actual reservation/hold terms and expiry only if meaningful, existing deposit reference where required by policy. C actual payment owner entry, approved override reason, signed evidence, broker conflict. D server time, current availability/version, required deposit status, price and expiry. X double-enter customer, contract number, payment account when no actual receipt. Primary `حجز الوحدة` when eligible; `حفظ طلب الحجز` when missing prerequisites (not equivalent). If server cannot confirm, preserve attempted details, message `الوحدة لم تعد متاحة للحجز. اختر وحدة أخرى أو حدّث القائمة.` No buyer name. Expiry versus confirm server transaction, one outcome. Paid/disputed reservation at expiry opens owner resolution, not silent release or refund. A timer display is informational, never authoritative lock. Existing 20k confirmed deposit linked to 240k down: 220k remaining, one receipt. Reserve and receive combined UX may use authorized server command or durable correlated owner results only; if one effect fails, say exactly which happened, resume known identity. No client-orchestrated financial saga.

### 6.4 RE-UX05 — Signed sale document, multiple buyers, direct record

Entry reservation conversion or already signed outside system, or draft preparation. I unit/party/offer/booking if present. R seller entity as context, valid unit/right, actual buyer(s) and roles, agreed price and plan, signed/effective dates and evidence when activating, agreed component rules and delivery conditions. C co-buyers and signed shares (not inferred financial liability split), representative/authority, approved discount, actual prior deposit link, external number, paper signed before system date, title/registration evidence, approved finance prerequisites. D immutable price/plan snapshot, unit eligibility, collected/allocated amount from owners, financial policy result, missing prerequisites, actual document reference. X mandatory lead/quote/booking if no such event, fictitious invoice, default whole-contract AR or automatic revenue, ordinary salesperson chooses ledger treatment. DocumentPage header + Sections (Parties and unit; Price and terms; Schedule; Evidence and review). Show compact read summary, avoid repeated tabs requiring reentry. Dedicated signer/evidence flow only as approved; uploading a PDF is not legal signing/registration or proof of title.

One primary `تفعيل العقد` if actually signed, legal and financial prerequisites supported and user authorized; draft `حفظ مسودة` for preparation; `تسجيل العقد والمستندات` if factual observation allowed but effectiveness blocked. Exact state result: `تم حفظ العقد — لم يُفعّل` plus specific reason, owner and next action. Existing conflicting signed papers retained restricted dispute, not second effective right or overwrite. Once effective, price/schedule/buyer/rights immutable by edit; dedicated change document. Current code does not prove sector invoice source; no fake `sales`/`direct` source, no dummy order, no forced generic Projects billing. RE05/pack must freeze one lawful invoice path. Do not expose production activation for unsupported country policy; independent preparation may continue. Print authorized contract versions, show unsigned draft as such, source owner and version; external electronic signature, registration integration not assumed.

### 6.5 RE-UX06 — Receive one payment, allocate many obligations

Open existing Payments receipt function from contract/customer, due list, or task search. Extend owner, do not create sector cash entry. I customer/contract if selected, legal entity/branch, allowed account context. R actual amount, actual method, account/recipient if money moved, actual business date. C different payer or intermediary/recipient and proof, bank reference and confirmation, currency/FX only per owner, multiple eligible contracts/obligations, actual note, optional approved allocation override. D eligible due/future/issued claims, prior credits, suggested allocation and leftover, actual result and receipt link, account permission. X duplicate contract entry, manual journal account, apply same receipt twice, make cheque cash, force all money to a single row, choose unrelated posting date without business reason. If account ambiguous ask; if sole valid default show read summary, no invisible account selection across scope. Suggested allocation oldest eligible only under approved policy, user can adjust permitted rows, not cross-party or cross-entity apply. Use owner preview and row version. Distinguish commercial linkage from actual Subledger application; future scheduled rows may not be AR. Amount, applied and unapplied all reconciled; pending bank proof not confirmed receipt.

Example F01: price1.2m, down240k including20k, first issued80k with50k collected → cumulative290k, 30k open, 880k future (assumed stated policy). Example F03: A30k/B80k due, receive100k once; approved split30k/60k, B20k remains, 10k unapplied. Do not silently spend remainder; F04 separate A80k/B80k variant 50k/40k. Preserve receipt ID and allocation result. `تم تسجيل الدفعة` only after actual owner confirmation; `تم استلام 100,000 — تم تخصيص 90,000 — غير مخصص 10,000` if true. If payment committed but application failed, display actual receipt and `استكمال توزيع الدفعة` without re-entering cash; if response lost, lookup original idempotency/owner source result, not new submission. When amount/currency/target changed under same key, reject conflict and start explicit new intent only after resolving original. Correct wrong allocation using owner reversal/application with reason; cash unchanged. Refund/reversal separate effects. Actual payer distinct from buyer; cross-party, unknown broker remittance and restricted rights only under RE-F3/F5 approved owner treatment; otherwise capture evidence not company cash. No fabricated pending payment with invented account.

### 6.6 RE-UX07 — Cheques and bank matching

Office instrument entry uses dedicated multi-row document, not 20 repeated dialogs. I buyer, contract, schedule and permitted treasury scope. R actual drawer/issuer, beneficiary if meaningful, bank and instrument reference, amount, due date, actual received date and custodian/location under owner policy. C nonmatching payer, multiple obligation links, physical evidence, outgoing instrument, partial custody/deposit, replacement and return reason, original instrument reference. D schedule suggestion, coverage vs remaining, duplicate candidate and current state, actual cleared amounts; no autogenerated receipt on row generation. X separate retyping of installment totals/dates when prefilled from plan; fabricated cheque number, bank or physical receipt. Batch paste from approved template with column map, validate rows and duplicate keys, highlight exact error, save only supported valid set with explicit counts and IDs, preserve other rows in draft. One cheque covering multiple installments or multiple cheques per obligation must show proposed mapping with sum caps; printed plan/cheque is not evidence of actual received instrument. No automatic grouping that changes agreed due dates. Protect cheque images/numbers via owner scope; display masked reference in worklist where appropriate.

Treasury worklist filters due/received/in custody/presented/cleared/returned/replaced/cancelled (proposed business labels, actual code freeze required). Dedicated owner action opens deposit batch with actual account/date/deposit reference, selected instruments and total. Bank reconciliation owner accepts matched evidence for partial or whole batch, fees and discrepancies; same bank statement line/webhook cannot duplicate collection. Return or replacement opens original detail with prior clearance/application state and reason; old instrument stays historical, new instrument linked; actual bank reversal and restored claim only if corresponding prior effect occurred. No duplicate restoration. Example F11 batch20/40/60k, first/third cleared =80k, remaining40k pending/returned according to evidence; one deposit does not imply all cleared. F09 80k cheque before clearance returns, replacement clears once; no fake cash. F12 outgoing50k replacement debit once. Gate RE-F2 must define exact instrument and accounting state before mutation; current Banking in-transit list alone is not proof. Existing manual payment screen cannot be treated as full cheque register; owner improvements may be shared with Construction.

### 6.7 RE-UX08 and RE-UX16 — Collections worklist and statement

Read-only worklist default due date window and status. Columns: customer/unit/contract, amount due under schedule, billed open where applicable, actual paid/applied, pending instrument coverage, overdue/next action, latest source freshness. Search by contract or authorized customer/unit; no need to know journal number. Compact summary of actual due/overdue and pending instruments distinct. No permission to view detailed financial data → minimal permitted action data from scoped owner endpoint, not leaked broad financial list. Actions: receive (owner), inspect contract, record contact through authorized CRM activity, permitted reminder, resolve discrepancy via owner. Consent, authorized recipient and effective customer identity required; do not send automatically on overdue status. Dispute or negotiated arrangement suppresses only rule-governed next action, not historical debt. My Work owner adapter only for real pending decision, no compulsory review of every receipt.

Statement `كشف حساب التعاقد` R as-of date only when needed (default current business date), I contract/currency; C component filter, historical version, authorized export. D price, actual/expected schedule, approved revisions, billed/open, cleared receipts, applications/unallocated, instrument statuses, refunds, assigned rights, fees and maintenance components, as-of/coverage. Distinguish balance of contract price from AR, future due from overdue, received cheque from cleared, gross receipt from net bank proceeds. Drill to authoritative records; include original references and evidence provenance. Unknown `—` with reason/coverage, no zero or empty list substitution. Print date, scope and status definitions; exclude sensitive fields without permission. No spreadsheet required to reconcile supported totals. Example 290k paid/30k open/880k future; if 10k maintenance received additionally, gross cash300k, price paid stays290k. Late source update refreshes view without overwriting unsaved form. No addition of same amount across schedule and AR.

### 6.8 RE-UX09a/b — Reschedule and early settlement

Dedicated change document from effective contract, not editing signed grid. I contract, current versions, source owner balances. R affected eligible rows or period, new agreed amounts/dates/terms, effective date, reason. C concession or changed component, signature/evidence, affected instrument replacement/return, actual finance policy/required authorization, exceptional override if permitted. D old and proposed schedules side-by-side read preview, paid/used rows immutable, unchanged earlier open balance, delta totals and linked effects, expected owner response. X regenerate all rows from original plan, mark existing payment twice, clear debt just because proposal saved, silently drop future rows. For F01 reschedule 880k future into eight110k, paid290k and open30k unchanged; used/cheque-linked rows require explicit owner resolution. Early settlement concession20k implies proposed remaining890k including30k current, not receipt. Preview total, cutoff and terms; finance credit/correction policy approved separately; action label `حفظ إعادة الجدولة` or `تطبيق التسوية` only if actual effect. If owner pending, show old effective vs proposed distinctly, no partial unauthorized change. Correction after closed period uses permitted posting/correction date with reason, preserves actual event date. No automatic waiver or illegal penalty.

### 6.9 RE-UX10 — Cancel reservation, terminate contract and refund

Distinct action per lifecycle; do not reuse Delete. I selected reservation/contract, existing receipt and refund references. R reason, actual/effective date, agreed/legal settlement terms and evidence, release condition where authorized. C lawful approved deductions and authority, actual refund beneficiary/account if payout, partial refund plan, returned instrument, possession dispute, commissioned recovery, owner correction/credit document. D paid/allocated and open balances, conditional refund obligation, actual paid refund and remaining, unit eligibility and effect sequence. X default cancellation fee percent, force refund at cancellation, release by timer, destroy documents. Before confirm preview three independent consequences: contract status, unit availability, financial settlement; legal condition and impacted instruments/commission shown. Example20k booking with approved lawful2k deduction →18k refund obligation; 10k payout leaves8k, not new refund again. Signed contract paid300k refund250k, 100k payout →150k due. Cancellation cannot release disputed property until approved criteria; later resale preserves history, reinstatement conflict safe. Refund through Payments/Subledger/Invoicing owner only; no invented credit notes or negative cash. Clear `تم إنهاء العقد — متبقي رد مبلغ ...` only when owner verified. If no policy, capture request/evidence and route authorized owner resolution, never pretend legal termination.

### 6.10 RE-UX11a/b — Buyer transfer and unit swap

Transfer: I old contract and party, R new authorized buyer reference, signed authority/effective date, actual remaining obligation treatment and reason; C co-buyer/representative, financier/assigned-right restriction, lawful fee (not default), new allocation evidence. D private consideration clearly separate, old rights/obligations vs proposed rights, outstanding financial state and dependent owner controls. X overwrite customer ID or move old payer history, count private transfer price as developer revenue/cash, automatic cross-party apply. Example private350k paid between buyers; 900k remaining preserved/transferred only through approved financial and legal path; old payment history remains. Prevent former buyer access and wrong reminder recipients after effectiveness. If unsupported legal/finance, evidence only and state `طلب تنازل — لم يتم نقل التعاقد`.

Swap: I old right/contract; R target unit from live authorized search, agreed new price/terms and effective date, reason; C transferable paid amount, fees/settlement and legal documents, conditional target bundle/financier. D old/new price, actual amount eligible to carry, difference and future schedule, target eligibility, source versions. X release original before target confirmed, duplicate receipt, infer transfer credit without approved rule. Example old1.2m/new1.5m, approved carry300k once → remaining1.2m. Confirm atomically validate exclusive rights and bundle; if target lost, preserve original effective contract, proposal saved if allowed, refresh alternatives. Finance effects atomic or durable owner-defined pending/recovery; no half-effective rights, no unsupported client sequence. Preview clear before/after and resulting state. Buyer/target identity not editable in old effective agreement. Keep legal record versions and source trace.

### 6.11 RE-UX12 — Broker attribution and commission

Use CRM lead/source and Directory broker party; sector attribution and eligibility rule snapshots. I customer/opportunity/contract, R applicable broker/employee agreement only if meaningful, attribution role/share where authorized and evidence; C conflict, split, reassignment, eligible trigger override reason and policy, recovery obligation. D potential/earned/payable/paid/reversed, rule trigger and actual collected amount, AP/payroll references. X automatically treat booking as entitlement, duplicate broker records, cash from private broker payment, count cheque as clearance, finance payout in sales screen. Competing attribution visible only to authorized manager, no silent duplicate entitlement. F13 commission24k, first12k eligible at signing, second after360k cleared (hypothetical approved terms), split60/40 gives7.2/4.8k first; full14.4/9.6k. Owner AP/payroll settlement with actual outcome. F14 valid clawback12k, recovered5k →7k remaining; not negative cash until collected. Use owner work for true exception, direct routine eligible record where policy allows. Report private commission amounts only to authorized role. External broker not required to log into TODIR.

### 6.12 RE-UX13a/b/c — Development cost, allocation, funding

Cost entry opens actual source owner with context: Purchasing service/material bill, Expenses site payment, Inventory issue, Projects cost source, optional Construction certificate. I project/phase/work package and cost category where resolved; R actual owner-required fact; C missing proof, prior bill/custody, approved period/valuation override. D actual source document, incurred/committed/paid separate, source lineage. X duplicate expense at payment, false stock receipt for service, new project ledger, compulsory Construction. If outsourced service cost120k paid100k AP20k, incurred cost120k once under approved classification; source/payment not added. Purchase→issue and certificate→invoice use owner cost authority, not sum both. Missing required invoice permits truthful operational evidence only as owner allows, not fake accounting posting.

Allocation dedicated form: I project/pool and authoritative source facts, R approved classification/pool scope and eligible units/driver policy only if real choice, cutoff date. C valid alternative driver, correction reason, sold-unit treatment/closed period with approved finance rule. D frozen denominator, source pool, allocations/residual, direct vs shared, unallocated amount, version, source totals and owner reconciliation. X freeform arbitrary formula engine, manual allocation of same pool twice, re-enter source invoices, all cost = capitalized. Preview row by unit with original/adjusted values and residual; no effect on signed price. F16 shared900k, units100/200 area, direct50/80k →350/680k; correction -90k →320/620k total940k; preserve original and delta. Missing driver/source shows unresolved/unallocated, no zero or blanket redistribution. Policy approval RE-F4 and accountant vectors before statutory posting. Management margin labeled projected vs accounting; no fake profitability.

Forecast: use existing Banking/Planning forecast surface, project context and selected as-of/horizon/scenario. R authorized assumptions only when changing scenario, C restricted/assigned-right authority, funding evidence/remittance, actual due date change. D actual usable cash, restricted cash, undrawn funding separately, dated expected receipts (not duplicates of cheque/AR), obligations, shortfall, confidence/source coverage. F20 actual1m + open1.2m + uncommitted ETC0.5m =2.7m (inclusive ETC1.7m also2.7m). F23 cash2m vs15m outflow no inflow →13m gap. F26 assigned nominal1m, finance proceeds850k and customer100k direct to transferee: no extra company cash; authorized claim/collection rights and remittance evidence, no automatic derecognition or fee from UI. Existing owner forecast assumptions versioned; no second treasury register. Financing portfolio engine and security issuance deferred; if required by pilot, block unsupported scope. Permissions protect lender/buyer details. No claim that Planning/Banking already support these exact projections.

### 6.13 RE-UX14–15 — Handover and Support

Delivery worklist by readiness, appointment, clearance result and unresolved tasks. Handover document I effective contract/unit, R actual date and recipient/authority, condition/checklist, acknowledgment/evidence where necessary. C meter/key count, defect/snag notes and attachments, actual late handover or recipient representative, approved exception to contractual clearance. D readiness, financial clearance under agreed policy, future due, existing delivery status, owner support reference. X mandatory paid-in-full by default, recognize revenue/title, fake approval, duplicate Support record. Contract permits delivery with future300k: actual handover with remaining plan. Keys already delivered without recorded clearance: preserve factual event with unresolved clearance, no false authority; do not overwrite financial status. Action `تسجيل التسليم` truthful, if future appointment only `تحديد موعد التسليم`. Repeated submission same occurrence. Handover sheet printed from actual version/date and permitted evidence. After-sales opens existing Support/Service authorized case, unit and customer context inherited, R category/description and actual contact channel, C defect photo/warranty reference, D case number and current owner state. No automatic warranty entitlement or community management. Case closure not contract closure. Protect former buyer data after transfer.

### 6.14 RE-UX17 — Opening migration and controlled bulk entry

Wizard only because mapping/validation/reconciliation are real stages: source upload → preview mapping → review exceptions/control totals → commit permitted owners → reconciliation and resume. R source/batch identity, cutoff, scope, source row business keys, approved mapping; I project/unit where known, C legacy IDs, missing history evidence, owner opening balances, outstanding instruments, prior effective rights, mapping override with reason. D counts, duplicate/overlap errors, missing fields, imported vs failed, expected and actual totals by currency and component/owner, differences, safe retry. X recreate historical receipts/GL, infer paid from untrusted Excel cell, mark unknown as zero, overwrite existing rights on duplicate. Preserve immutable provenance and authorized attachments. Spreadsheet formulas/cached values not trusted accounting facts; display unresolved differences, require approved opening owner path. F27 historic aggregate290k and opening AR30k under stated fixture, outstanding cheque preserved as instrument, no fake 290k historic receipt. Save confirmed rows with stable source keys and controlled batch semantics (atomic or explicitly per row); retry only unresolved rows or original request. Cross-owner opening commits require durable outcomes/reconciliation; cannot advertise ready if partial. Access and export restricted. For daily bulk input use governed dedicated grids, not migration wizard; same validation and row identity principles.

### 6.15 RE-UX18 — Portfolio and action drill-through

Read-only management workspace with time range, legal entity scope, project/phase and currency if meaningful. Use existing DashboardPage or compact ListPage summaries, no decorative hero. Metric definitions: current effective sale rights count (exclude cancelled/duplicate history), net signed price as-of, cash actually received/cleared and net proceeds separately, actual AR and contractual future, overdue denominator, pending instruments, refund liabilities, actual vs committed vs projected EAC, restricted/assigned cash, handover readiness. Group by currency unless approved conversion and rate snapshot. Every total has source/as-of/coverage and owner filter drill-through; no false zero on missing data. Do not sum unit allocations plus source pool or projected future receipts plus same AR. Compare plan and actual without claiming revenue or profit from contract sales. Scoped historical report preserves old versions on buyer swap/resale. Existing Planning/Analysis/Accounting owner capabilities reused where proven; if analysis recommendations added later read analysis skill and keep decision vs evidence states distinct. No unverified dashboard totals from browser aggregation of partial pages.

## 7. Exception grammar and business copy

Decision on each action: (1) Does a real event exist or is this preparation? (2) Is actor and record scope authorized and lifecycle active? (3) Are legal/financial prerequisites, current versions and owner capabilities satisfied? (4) Does applicable configured policy require an actual approval? If all valid and direct permitted, execute once. If only factual capture allowed, persist evidence with explicit non-effect state, responsible owner and precise next action. If approval truly required, use existing Platform Approval for owner resource/version; no invented `Approved` on behalf of someone else, no routine blanket queue. If unauthorized, no record disclosure or side effects; if unavailable, preserve permissible unsent draft and retry/recover. A factual observation must not turn into a duplicate commercial/financial source. Distinguish task, notification, approval, evidence, and actual business outcome; close work only from owner result. Track outstanding exceptions by owner, reason, age, source, next action and resolution; no second task engine.

| Meaning | Proposed Arabic / English copy | Required behavior |
|---|---|---|
| Unsent | لم تُرسل البيانات بعد / Not sent yet | local draft, no success |
| Saved draft | تم حفظ المسودة / Draft saved | server reference if actual server save; local vs server explicit |
| Actual evidence only | تم تسجيل الواقعة — لم تُنفّذ التسوية / Recorded; settlement not completed | specific missing prerequisite and permitted next step |
| Known receipt, pending allocation | تم تسجيل الدفعة — التوزيع غير مكتمل / Payment recorded; allocation incomplete | resume same payment, no new cash |
| Instrument received | شيك مستلم — لم يُحصّل بعد / Cheque received; not cleared | not cleared cash |
| Approval pending | بانتظار موافقة على [business action] / Awaiting approval | actual policy/owner request only |
| Conflict | تغيرت حالة الوحدة. حدّث القائمة / Unit status changed; refresh | safe alternate, no buyer leak |
| Stale preview | تغيرت البيانات منذ المعاينة. راجع القيم المحدثة / Data changed; review updated values | preserve draft and revalidate |
| Missing evidence | تحتاج إلى استكمال [document] / [Document] required | explain owner requirement, save if permitted |
| Missing value | غير متاح / Unavailable | em dash amount; reason and retry, not zero |
| Genuine no data | لا توجد أقساط مستحقة في الفترة / No installments due in this period | only confirmed empty; reset filters if needed |
| Disabled | الإجراء غير متاح في وضع القراءة فقط / Read-only; action unavailable | fail closed |
| Actual completed | تم حجز الوحدة / Unit reserved (or actual named owner result) | reference, timestamp and relevant totals |
| Reversed | تم عكس الحركة / Reversed | original retained; reference and reason |

Arabic strings are proposed market-language extensions; check existing glossary before implementing, approve semantic English equivalent, use existing canonical translations for common owner concepts. All titles, labels, status, aria-label, error, empty, notifications, print/export and help use i18next resources with parity; no raw enum, GUID, untranslated key or technical language. Prefer `جدية الحجز`, `قسط مستحق`, `دفعة غير مخصصة`, `شيك مرتد`, `تنازل عن التعاقد`, `إعادة جدولة`, `محضر تسليم`, `حقوق تحصيل محالة`; do not translate business terms literally. Distinguish generated/reviewed/accepted/rejected/deferred/suppressed/disabled/no-material/no-data/incomplete/unavailable per GOV03/GOV04. Generic toast must not hide pending effect. Use owner error map with local field and action; no silent fallbacks.

## 8. Six mandatory states, security, freshness and recovery

Every listed view, drawer, tab, form and list: loading skeleton no layout shift; guided genuine empty with permitted CTA; actionable error and retry; no permission state and no forbidden action; partial/filtered with coverage; stale/concurrency with refresh/version and unsaved input preservation. Also validate lifecycle states, network, lost response, known committed partial effect and evidence-only capture. No permission is not empty. Partial source unavailable is not zero. Loading permissions fails closed; hide mutation in ReadOnly/WindDown, permitted historical reads remain. Entitlement does not imply active module, and both are separate from record permission. No bypass via direct URL or browser stale cache.

| Surface | Owner / scope and freshness decision proposed | Invalidate / recovery |
|---|---|---|
| Unit search/inspector/hold | sector authorized entity/project/right scope; PostgreSQL/API authoritative, revalidate on focus/explicit refresh and before confirm; cross-user refresh contract freeze RE05 | reserve/release/expire/sale/swap affects unit, list counts, offers eligibility, portfolio; don't rely on staleTime or client lock |
| Offer/contract/schedule | sector version, scoped party and entity; preview fresh at confirm | price/terms/revision changes invalidate relevant offer/contract/statement not signed history; preserve draft if new version |
| Payment/cheque/statement | Payments/Banking/Subledger + sector owner links; scoped entity/account/party/contract; authoritative status lookup | completion/application/reversal/clearance/refund/reconciliation invalidates related receipt, open items, instrument, statement, due, forecast; unknown response lookup stable original intent |
| Costs/forecast | Projects/Accounting/Banking/Planning + sector projections; scope/as-of/version and source watermark represented as business freshness | source correction/commitment/driver/new forecast invalidates affected project/unit/portfolio; show partial and actual as-of |
| Handover/support | sector and Projects/Support, authorized unit/customer | actual handover/case state invalidates relevant record and worklist; financial clearance separately revalidated |
| Migration/setup | owner batch and scope with stable row identity | commit/correction invalidates affected owner records, control report and availability; resume original batch |

TanStack Query owns frontend server state; query-key dimensions only those materially changing scope/response. Never client-supply tenant identity; authenticated server session binds tenant. Legal entity, branch and membership context from trusted effective access, never invented default ID. Tenant-level master references not artificially partitioned. Scope switch clears/invalidates affected cache and access, abort stale requests, prevent response from old scope rendering; protect unsaved form before switching, never automatically replay into new context. Logout/session expiry clears protected drafts/cache; no credentials or MFA proofs in browser storage. No browser Redis. For highly volatile authority and sensitive low-volume reads choose PostgreSQL/API-only initially; any caching/polling needs documented owner revision/freshness contract, bounded queries and real outage/isolation evidence. No performance guarantee. UI disable first click while submitting, actual idempotency key stable for semantic intent, expected version; owner rejects conflicting payload. Exact API/header shape verify against actual contract, no invented endpoint. Source lookup after timeout, not fresh key on retry. Never implement cross-owner multi-step financial saga in browser; owner atomic operation or durable resumable result with explicit partial states. Frontend only shows known status.

Draft safety: use `DirtyFormGuard`, governed draft/recovery adapter when data classification permits; current adapter sessionStorage is not server persistence and may fail. Avoid storing KYC docs, bank data, cheque details or confidential contracts in client storage; sensitive drafts require owner-approved server draft or memory-only handling. No persistent offline posting or queued mutations in MVP. Network banner plus per-operation status; offline read may display clearly stale permitted state only, no availability promise. On reconnect reauthorize, refresh and resolve original intent before retry. No unsent financial action silently replayed after logout or switch. Record protection and attachment download through verified platform file refs and owner access; no private identifiers in URL, analytics logs or error text.

## 9. Native design and concrete component evidence at pinned SHA

| Source inspected | Current source evidence | Decision for Agent / open gap |
|---|---|---|
| `frontend/modules/crm/routes.tsx` L34–84 | CRM destination registry and guarded leads/opportunities/activities/management | Reuse CRM routes and public contract; do not clone lead management; verify property context support |
| `frontend/app/router/destination-registry.ts` L28–141ff | Banking destinations and modes, CRM registry | Register new sector independent tasks through same registry after exact permissions freeze |
| `frontend/app/shell/command-palette-registry.ts` L30–68,71ff | Effective-access checks and fail-closed helper | Reuse guarded task indexing; verify no unauthorized shortcut/recents |
| `frontend/modules/projects/pages/project-workspace-page.tsx` L96–143,238–251,402ff | Contextual record tabs and financial query | Reuse Projects workspace link, no duplicate costing tabs; exact scope and cross-sector sources need RE05 |
| `frontend/modules/payments/features/receive-payment-dialog.tsx` L49,54–59,110–129,177,230 | PartyPicker, AccountPicker; create then complete calls; ISO date default | Reuse owner entry, verify business local date and contextual prefill; durable server effect/recovery and multi-allocation not proven by this code |
| `frontend/modules/payments/features/apply-payment-dialog.tsx` L32–48,75–110,221,348 | Current selection is one `targetOpenItemId`; owner open item query | Extend existing application editor for eligible multi-row contracts; no duplicate sector payment editor; backend multi-line contract from RE03 needs latest verification |
| `frontend/components/primitives/combobox.tsx` L30–58,566–581 | Shared ComboBox supports `onCreateNew` | Use authorized reference pickers; no free-text IDs; search/quick-create proof required |
| `frontend/components/grid/use-fast-grid-navigation.ts` L11–13,37–86 | Keyboard Enter progression/add row and save hook | Use existing keyboard grammar in isolated schedule and cheque forms; actual paste/bulk validation not proven |
| `frontend/components/forms/draft-storage.ts` L23–45,63–87 | Session storage and clear helpers | Reuse only if safe classification and scoped identity; no offline authority |
| `frontend/components/primitives/network-status-banner.tsx` L5–39,66 | Online/offline event and reconnected UI | Reuse banner, add owner recovery result; online flag not proof of server commit |

Current `#102a43` topbar, `#f0f4f8` canvas, white card and `#cbd5e1` border are governed tokens from frontend manual, not a new color palette. Use existing shadows, spacing, typography, icon library and high contrast. No new CSS framework, bespoke button, table, form or second theme. Compose page archetypes, shared `DataGrid`, `Dialog`, QuickPeek/Detail drawer, money/date/quantity and status components, existing validation summary, form actions, help and skeletons. Verify actual exports/props in Discovery Gate; examples above do not authorize invented component APIs. Cross-module imports only public contract; no internal module import shortcut. Role grouping is same shell. The board, if retained after validation, uses approved accessible shared surfaces and same source, not an alternative UI framework. RTL logical CSS, mirrored layout/navigation, BidiText for mixed unit code/Arabic, natural numeric/currency presentation with shared formatter. Do not flip semantic symbols improperly. Tooltips accessible, contextual help near terms like 'دفعة غير مخصصة', 'المبالغ المستقبلية', 'شيك غير محصل'; explain what changes, not database rules.

## 10. Mobile, keyboard, bulk, print and accessibility acceptance

Mobile web: 390px test target plus actual supported breakpoints; sales search, booking and collection one-column focused form with visible primary action, no horizontal scroll for ordinary entry. Table with complex financial columns may use governed responsive approach/read detail, never hide essential amounts or status. Tablet/desktop office: compact header, keyboard-first multi-row editor, Enter next cell/add row using existing hook, only approved save shortcut, no accidental submit from multiline note, predictable tab/shift-tab, keyboard selection, visible focus, focus restored after dialog. Paste tabular rows in dedicated form, show preview row index and errors, map dates/decimal separators and confirm currency; no Excel formula execution or pasted IDs/paid state; duplicate reference validation and partial batch semantics explicit. If owner atomic batch, reject and preserve all rows until corrected; if owner per-row commit, show exact counts and original identities, retry failed only. No one modal per cheque or installment. Support keyboard and screen reader for board/list alternative, focus and status announcements (not color only), accessible error links, contrast and touch targets; no flashing status. Use localized date input; preserve actual business timezone. Verify Arabic RTL and English LTR on real API. Print/export from versioned authoritative view with date/currency, component totals, permissions and safe redaction; no external spreadsheet needed to calculate or reconcile in-scope reports. Bulk print cheques only if real owner capability, approved templates and verified business requirement; not assumed launch feature. Generated sheet is not evidence of actual receipt or signature.

## 11. Acceptance design — user task, not button click

All acceptance below is planned, NOT RUN. Retain RE01–03 exact scenario IDs (appendix trace) rather than replacing them with shallow screenshot tests. UI proof must use canonical Development Seed and real frontend/API/PostgreSQL, disposable mutation scope, actual backend readback including owner records and financial control totals where approved. Inspect final Arabic RTL and English LTR screenshots yourself after last change; fixtures/mocks alone cannot pass real-stack gate. For restricted roles prove direct URL/API rejection, no cached disclosure, and discoverability of authorized narrow task. Test happy and actual exception in same journey. Each row below includes observable user result and critical invariant; exact underlying financial postings await approved vectors RE-F1–F5.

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

### 11.1 Proposed human and volume targets (not measured, not guarantees)

Recruit a proposed 6–10 representative staff across sales/contracts, collections/treasury, accounting/project controls and delivery/support; include novice/experienced and at least two branches or concurrent sessions. Use anonymized real-like datasets (one small building, one large project with thousands of units and long schedules, multi-entity with restricted user). Observe existing process first; compare exact task on real TODIR, not vendor feature list. Start timer when task intent and known context provided, end after committed truthful result and user can explain it. Record completion, active elapsed time, errors/re-entry, assistance, clicks/decisions, lost work, source reconciliation and confidence. Exclude actual waiting for external signatures, policy decisions or banking clearance from routine active entry timing, report separately. Proposed median targets: available unit search ≤30s; compare two prepared offers ≤90s; eligible hold ≤60s; simple contextual verified receipt 30–60s; batch of 20 prepared cheque rows ≤3 min active entry with paste (exclude physical scanning/verification); statement lookup ≤30s; ≤2 meaningful navigation actions to common receipt/hold from known context; zero repeated entity/customer/unit entry, zero false financial result, zero duplicate right/payment, zero unsupported operational spreadsheet dependency. Five-second comprehension question at each entry. Validate one normal and one exception per role; report distribution and failures, no claim superiority without evidence. Product gates are blocking regardless of median speed. Performance target for bounded/paginated requests to be frozen with actual seed and measured runtime in RE05; no speculative frontend caching. Record untested roles/markets explicitly.

## 12. Agent contract — enforceable Discovery and Pre-Code Card

This section is required in the consolidated Module Pack; not permission to begin implementation now. Do not copy the entire repository manuals or invent a second governance system. Agent uses current canonical checkpoint and coverage matrix. For each authorized journey, fill actual source, owner endpoint and permission details after reading current code, not placeholder IDs. Complete each end-to-end journey, then automatically proceed through remaining authorized scope, fix in-scope defects, inspect final evidence. For frontend-only mission, finish independent work and report exact backend gap; combined mission addresses owner changes under backend manual/skill. No silent scope reduction, no false `COMPLETE`, no repeated unrelated debugging. One-pass discovery, focused tests while developing, complete required gates after last relevant change, rerun affected evidence if modified. Root/manual conflict resolution and actual current gate commands supersede abbreviated reference lists.

Pre-Code Card template (one per distinct screen/form/action, may group only identical owner form contexts with explicit differences):

```text
Journey ID / canonical pack section / authorized scope:
Current SHA and actual files opened (root, scoped, skills, profile, references, owner pack/code/tests):
User and business task / five-second comprehension / target completion:
Entry route + owner destination registry ID + mode + exact permission and entity/record scope:
Session/workspace/record/master context I (single-option selectors suppressed):
Minimum fields R; reason, validation, source owner and lifecycle for each:
Conditional C, trigger, permitted override and evidence:
Derived D; authoritative preview, source version and meaningful date/currency:
Removed X; why no user decision necessary; no technical field or duplicate entry:
Existing components/public API and page archetype; primary consequence action:
Actual read/write endpoint, DTO, idempotency/version, owner effects and partial recovery:
Freshness query keys, invalidation, cross-user contract, scope transition, offline/draft decision:
All six UI states + business lifecycle/blocked/unknown/partial correction outcomes:
Arabic/English market glossary and semantic label/error/help/print/accessibility review:
Security/legal/financial prerequisites and actual optional approval rule:
Exact seed, RTL/LTR mobile/desktop, narrow roles, API/PostgreSQL readback, concurrency and failure proof:
Acceptance IDs, evidence references, last relevant change, PASS/FAIL/NOT RUN and next action:
```

Worked card: RE-UX06 from contract (design-level, not executable API specification). Actor collector receives actual cash; knows customer, contract, entity/branch and currency. Required amount, actual method/account when not resolved, actual date; conditional payer/recipient proof and allocation choice; derive eligible open items/contract obligations, suggested allocation, actual completed payment/applied/unallocated. Remove tenant/company ID, repeat party, journal account and raw reference input. Existing receive-payment-dialog and apply-payment-dialog are owner surfaces, extend their context and multi-line handling if RE05 confirms, not new sector cash form. Exact route permission and idempotent operation/owner response remain RE05 gaps. API-only authority, invalidate related contract and owner statement after successful effect, scope clear, no sensitive browser draft, lost response lookup original. Copy `تم تسجيل الدفعة — التوزيع غير مكتمل` only when true; optional policy approval only if actual requirement. Real proof RE4-U09–12, U32–37 with F01 and F03/F04, two simultaneous sessions, failed application after receipt, RTL/LTR and post-commit database readback. This is a filled business-level example; Agent must supply exact implementation contract before coding.

### 12.1 Seven blocking product gates (from current Skill and frontend manual)

| Gate | Pass criterion for all affected journeys | Evidence required |
|---|---|---|
| Product Simplicity | common routine action obvious, actual task complete without unrelated module transit, no forced approval | inspected real flows, user task and click/decision measure |
| Context Inheritance | trusted scope, known record values inherited; no single-option selectors; switch safe | two scopes/roles and known vs ambiguous context proof |
| Field Necessity | each displayed R/C has reason/owner/validation; no raw IDs or optional clutter | Pre-Code Card and rendered screen audit |
| Workflow Efficiency | direct owner action, no re-entry, fast grid and recovery, no Excel workaround | normal + exception, bulk task timing and actual committed result |
| Market Language | approved Arabic/English terminology and clear consequence | inspect labels, buttons, status, error, export and help in both locales |
| Localization Semantics | i18next parity, RTL/Bidi, states truthful and distinct; no raw keys | localization guard, real RTL/LTR and responsive inspection |
| Real Product/UX Acceptance | real API/PostgreSQL/seed, narrow-role and owner effect, final browser inspection | screenshots opened after last change, actual owner readback, human pilot separately |

For implementation full frontend verification follow `frontend/AGENTS.md` §8 after last change: module-boundary architecture, strict typecheck, unit/domain tests, OpenAPI drift, production build, repository-wide release gates, complete Playwright suite, whitespace/diff checks, authorized scope isolation; execute localization verification per §0.2 and skill when changed. Use exact commands from current manuals/package scripts, not guessed scripts or shorter reference lists. Record command, result, counts and evidence after last relevant change; report each PASSED/FAILED/NOT RUN. A full implementation mission also requires backend/DB/security/manifest/seed/owner tests and actual runtime proof per root/backend instructions. Final coverage matrix `canonical requirement → business rule → persistence → backend/API → Development Seed → frontend UX → automated test → real runtime proof → PASS/FAIL`. No success from screenshot alone, no conditional test that skips hard state, no screenshots claimed inspected unless opened. No repository/build/test execution in this research; all implementation proof NOT RUN.

## 13. Decisions, freeze gates and handoff

| Decision | Status / next action |
|---|---|
| One TODIR shell, existing skill/governance, no duplicated owner forms/roles | binding repository/user direction; validate actual component support |
| Direct routine authorized path, optional policy approvals; fact capture without invented effect | binding product direction; owner legal/financial controls mandatory |
| RE-UX01–18 and 24 subjourneys, 7 grouped task concepts | proposed IA; exact routes, modes, scopes and permission strings freeze RE05/pack |
| Unit list default, alternate accessible floor board only if justified | research decision, no committed new visual framework; human validation |
| Contextual owner receipt, multi-allocation and cheque batch, statement projection | required workflow direction; actual owner seam and financial treatment unresolved RE-F1–3 |
| Cost allocation/forecast and assigned-right references | scope derived from RE03; RE-F4–5 approval and exact owner contract required; advanced financing deferred |
| Mobile web, keyboard grid, bounded paste/import, no persistent offline posting | proposed launch boundary; safe retry/unsaved recovery mandatory; reassess if field evidence requires offline |
| 6–10 person pilot and timing targets | hypotheses, not measured; RE-F7 |
| Canonical technical pack, exact contract schemas, dependencies and route names | RE-F6 open; no coding authorization |

Next executable research step: RE05 — Code Gap Analysis & Integration. Pin latest dev; inspect actual backend endpoints/services/repositories, schema, manifests, tests and frontend owner surfaces/routes/contracts for every task and RE4-U01–38. Classify `reuse unchanged`, `reuse with contextual adapter`, `extend owner`, `new Real Estate domain`, `blocked/deferred`. Confirm exact data ownership, owner idempotency/transaction/recovery, legal/finance permission and single issuance path; map shared Construction gaps (direct settlement, custody, cheque/batch, cost and common foundation) once, not two implementations. Check actual UI and contract local date, multi-allocation, role guards, cache scopes, print and support seams. Resolve essential finance/legal gates and merge research in final canonical pack before agent mission. User keeps this research as supporting evidence; no repository change until authorized. This document does not claim field completeness, competitor superiority, real stack tests or human validation. The absence of internal developer source samples and unclosed RE-F gates remains material. Current source snippets are evidence of code, not full implementation coverage.

## 14. Source register

All external sources below were opened during this turn (2026-12-13). Vendor sources are public workflow documentation/claims only. No quotations beyond short product terms, and no independent live trial.

- W01 [Nama Docs — scenario real estate developer](https://docs.namasoft.com/ar/business-scenarios/scenario-real-estate-developer.html), L67,89–119; workflow and opening migration.
- W02 [Ezees ERP — real estate guide](https://help.tebalink.com/real-estate.html), L202–212,239–251; contract collection and register, unsafe deletion behavior not adopted.
- W03 [Cheques Egypt — real estate payment plans](https://cheques-egypt.com/docs/payment-plans), L63–119; templates, customized plans, frozen rows, combined instruments and batch printing.
- W04 [Aqartab — FAQ](https://aqartab.com/ar/questions), L82–102,125–141; vendor claims for Arabic, bank import/matching and bulk cheques; no claim tested.

Repository paths in §§1,9 refer to pinned SHA `c774051b2234ca4f6afdaa205c484c1222f011e3` and are accessible to authorized repository readers at `https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/` + listed path. Earlier RE01–03 source registers are inherited research references, not asserted reread externally. Actual source file excerpts and acceptance matrices from local study files were reopened as stated in §1. This research uses source inspection, not a browser runtime review. No source files modified.

## Appendix A. Full predecessor acceptance crosswalk

This appendix preserves every predecessor acceptance ID. Crosswalk is to planned RE4 UX acceptance, not evidence that previous financial/legal tests pass. Where multiple scenarios share a journey, preserve the exact separate test fixture in the original research. Financial owner assertions are additional mandatory proof, not replaced by the UI test.

### TODIR_REAL_ESTATE_DEVELOPMENT_FIELD_REALITY_AND_UX_RESEARCH_01.md

| Predecessor acceptance | RE04 planned proof |
|---|---|
| RE-A01 | RE4-U01 |
| RE-A02 | RE4-U03 |
| RE-A03 | RE4-U03 |
| RE-A04 | RE4-U04 |
| RE-A05 | RE4-U04 |
| RE-A06 | RE4-U06 |
| RE-A07 | RE4-U07 |
| RE-A08 | RE4-U08 |
| RE-A09 | RE4-U09 |
| RE-A10 | RE4-U10 |
| RE-A11 | RE4-U14 |
| RE-A12 | RE4-U11 |
| RE-A13 | RE4-U17 |
| RE-A14 | RE4-U19 |
| RE-A15 | RE4-U20 |
| RE-A16 | RE4-U22 |
| RE-A17 | RE4-U22 |
| RE-A18 | RE4-U23 |
| RE-A19 | RE4-U24 |
| RE-A20 | RE4-U27 |
| RE-A21 | RE4-U27 |
| RE-A22 | RE4-U30 |
| RE-A23 | RE4-U31 |
| RE-A24 | RE4-U34 |
| RE-A25 | RE4-U33 |
| RE-A26 | RE4-U36 |
| RE-A27 | RE4-U37 |
| RE-A28 | RE4-U34 |

### TODIR_REAL_ESTATE_DEVELOPMENT_UNIT_INVENTORY_SALES_CONTRACTS_AND_CUSTOMER_LIFECYCLE_RESEARCH_02.md

| Predecessor acceptance | RE04 planned proof |
|---|---|
| RE2-A01 | RE4-U01 |
| RE2-A02 | RE4-U03 |
| RE2-A03 | RE4-U01 |
| RE2-A04 | RE4-U01 |
| RE2-A05 | RE4-U03 |
| RE2-A06 | RE4-U04 |
| RE2-A07 | RE4-U04 |
| RE2-A08 | RE4-U04 |
| RE2-A09 | RE4-U06 |
| RE2-A10 | RE4-U03 |
| RE2-A11 | RE4-U03 |
| RE2-A12 | RE4-U05 |
| RE2-A13 | RE4-U07 |
| RE2-A14 | RE4-U08 |
| RE2-A15 | RE4-U08 |
| RE2-A16 | RE4-U10 |
| RE2-A17 | RE4-U14 |
| RE2-A18 | RE4-U17 |
| RE2-A19 | RE4-U17 |
| RE2-A20 | RE4-U18 |
| RE2-A21 | RE4-U20 |
| RE2-A22 | RE4-U21 |
| RE2-A23 | RE4-U19 |
| RE2-A24 | RE4-U19 |
| RE2-A25 | RE4-U22 |
| RE2-A26 | RE4-U27 |
| RE2-A27 | RE4-U30 |
| RE2-A28 | RE4-U31 |
| RE2-A29 | RE4-U34 |
| RE2-A30 | RE4-U36 |
| RE2-A31 | RE4-U11 |
| RE2-A32 | RE4-U23 |

### TODIR_REAL_ESTATE_DEVELOPMENT_FINANCIAL_OPERATIONS_COLLECTIONS_AND_DEVELOPMENT_COSTING_RESEARCH_03.md

| Predecessor acceptance | RE04 planned proof |
|---|---|
| RE3-A01 | RE4-U06 |
| RE3-A02 | RE4-U09 |
| RE3-A03 | RE4-U29 |
| RE3-A04 | RE4-U10 |
| RE3-A05 | RE4-U10 |
| RE3-A06 | RE4-U05 |
| RE3-A07 | RE4-U12 |
| RE3-A08 | RE4-U11 |
| RE3-A09 | RE4-U11 |
| RE3-A10 | RE4-U12 |
| RE3-A11 | RE4-U05 |
| RE3-A12 | RE4-U14 |
| RE3-A13 | RE4-U14 |
| RE3-A14 | RE4-U15 |
| RE3-A15 | RE4-U14 |
| RE3-A16 | RE4-U17 |
| RE3-A17 | RE4-U18 |
| RE3-A18 | RE4-U20 |
| RE3-A19 | RE4-U21 |
| RE3-A20 | RE4-U19 |
| RE3-A21 | RE4-U19 |
| RE3-A22 | RE4-U22 |
| RE3-A23 | RE4-U22 |
| RE3-A24 | RE4-U29 |
| RE3-A25 | RE4-U23 |
| RE3-A26 | RE4-U24 |
| RE3-A27 | RE4-U24 |
| RE3-A28 | RE4-U25 |
| RE3-A29 | RE4-U24 |
| RE3-A30 | RE4-U25 |
| RE3-A31 | RE4-U26 |
| RE3-A32 | RE4-U26 |
| RE3-A33 | RE4-U27 |
| RE3-A34 | RE4-U30 |
| RE3-A35 | RE4-U34 |
| RE3-A36 | RE4-U33 |
| RE3-A37 | RE4-U37 |
| RE3-A38 | RE4-U31 |

**Status:** 98 predecessor IDs mapped (28 + 32 + 38); 38 RE04 planned acceptance IDs. Cross-cutting RE4-U32–38 apply to every applicable predecessor. No tests executed.
