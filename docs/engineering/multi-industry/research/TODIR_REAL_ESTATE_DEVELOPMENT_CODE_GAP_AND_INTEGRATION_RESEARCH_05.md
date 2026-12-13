# TODIR Real Estate Development — Code Gap Analysis & Integration Design

**Research 05 | v1.0 | 2026-12-13 | Source-level design research, not an implementation mission**

Repository: `ahmedAbdelal96/todir-erp`; pinned `dev` = `c774051b2234ca4f6afdaa205c484c1222f011e3` (2026-12-13 17:32:22 UTC). The branch head was checked again during this study and matches RE04. RE01 used `14261f40968516b829f5f94d2ac11588236c91c3`; RE02–03 used `4e408d24645bb21dba81b5c72b3cee29c3ea6fa3`. This report uses the pinned source where reopened; older research findings not independently reopened are explicitly inherited, not claimed as new verification. No code, migrations, repository documentation or live tenant data changed. No deployment, database introspection, build, browser run, tests or user pilot performed. Every proposed interface, permission, state and schema in this report is a design candidate until the canonical pack and shared foundation freeze.

## 0. Executive decision and evidence discipline

Implement **one native Real Estate Development vertical**, not a property-themed fork of Sales or Inventory, not a second ERP. Keep the authority for legal property identity, exclusive commercial rights, signed commercial terms, contractual obligations, alterations and handover in the sector. Retain Directory, CRM, Projects, FinanceBase, Payments, Banking, Subledger, Invoicing, Tax, Ledger, Accounting, Planning, Purchasing, Expenses, Inventory, Payroll and Support as owners of their actual facts. Construction is optional execution context, not a prerequisite for outsourced development. Never implement a universal contract/approval/financial engine simply to share code between the two sectors.

The complete repository tree at the pinned commit was returned with `truncated=false`. It lists 28 module manifest directories including Sample and no Construction or RealEstateDevelopment module manifest. This verifies their absence as registered business module directories in that tree, not the absence of every analogous capability. Selected repository source, DTOs, services, schema bootstrap scripts, frontend code, existing test declarations and governance documents were inspected. Bootstrap SQL is **not** deployed database metadata. Existing test names and source bodies are evidence of test intent, never of passing runs. No public-market claim is added here: RE01–04 provide the market/problem evidence, and their limitations remain. We have no redacted internal developer contracts, cheques, statements, broker settlements or user observation yet. Contractor workbooks are not developer evidence.

Classification used throughout: **R** reuse an established owner function; **C** contextual reuse (needs a tested public context adapter, not a clone); **E** extend/correct the existing owner; **N** new sector behavior; **G** gated effect (legal/finance/architecture policy not signed); **D** explicitly deferred unless required by pilot. `R` is source fit, not runtime certification. Evidence tags **V** = directly verified selected source at current pin; **I** = inherited from earlier research (recheck before coding); **P** = proposed design; **U** = unverified seam. Priorities P0 = integrity or indispensable journey, P1 = required completion or efficiency, P2 = scope-conditioned. Priority is execution order, not a license to drop a documented MVP requirement.

### 0.1 Most consequential verified findings

1. Sales reservation is stock-oriented: `SalesService.cs` L132 and L306 calls Inventory with variant, warehouse and quantity. A property hold is not a stock reservation, even if Sales supports a non-stock description line. A legal unit cannot be a fake SKU, or be issued from a warehouse at key handover. New exclusive-right authority is required.
2. The existing generic CRM conversion and sales quotation bridge are usable for ordinary sales but insufficient to authorize property rights. CRM owns the lead/opportunity/activities. Sector owns typed property interests, brokerage attribution and real-estate offer/contract. Do not create a second CRM or force a lead before direct signed-contract entry.
3. Payments already accepts **1–50 application lines** for a completed qualifying payment; same party, same currency and direction checks are explicit (`PaymentsService.cs` L456–490). Existing ApplyPaymentDialog builds a one-element array (`apply-payment-dialog.tsx` L99–110). Multi-installment allocation is mainly a contextual owner/UI extension plus missing commercial-to-financial linkage, not a new settlement engine.
4. The current receive dialog creates then completes a payment (`receive-payment-dialog.tsx` L116–129). A lost response between steps requires durable recovery and exact owner identity. It sets a date via UTC ISO substring at L49, a potential local-business-date defect around midnight. No claim a duplicate cash event or wrong date occurred in production.
5. Current cheque-in-transit query is `method='Cheque'` and payment state Draft/Pending (`PaymentsRepository.cs` L1371–1386). Banking reads that owner projection (BankingService L132–135). This does not establish physical instrument custody, maturity, presentation, return/replacement, outgoing paper, many-to-many commercial coverage or actual clearance. Extend Payments/Banking, not a sector cash ledger.
6. `InvoiceSourceRequestMapper.cs` L18–30 and `invoicing-forward-fix-z-direct-source.sql` L9–12 both exclude real estate as source. API-only whitelist changes would be insufficient. Finalization already posts Ledger and creates Subledger schedule items in one transaction (InvoicingService L305–380). Preserve this authority, add an explicit trusted sector source with approved billing/recognition rules; do not misuse a `projects`, `sales` or `direct` label. Signing is not automatically financial-document issuance or revenue recognition.
7. Subledger guards reject different parties and AR/AP mixing (SubledgerRepository L1320–1335), and control-role/context mismatches. They must survive third-party payer, broker, assignment and noncash settlement additions. An external settlement is not ordinary cross-party apply and not fictitious bank payment.
8. Projects already persists typed cost facts, correction links and commitments; supplier invoice actualization locks the linked commitment, deduplicates source and caps actuals (ProjectsRepository L297–341). Reuse facts and reconciliation; developer-specific land/common/unit allocation is new. Do not auto-capitalize land held for sale through FixedAssets, or count both invoice and cash settlement as cost.
9. Support offers `AddCaseReferenceRequest` (SupportContracts L33–34) and owner handoff interfaces for CRM, Sales and Payments. Property reference acceptance, authorization and portal isolation are unverified. Reuse Support case workflow, explicitly extend permitted context and revocation if necessary; no duplicate case table.

## 1. Reopened sources, governance and scope

All four previous real-estate Markdown files were reopened from supplied attachments, as were the master plan v1.1, Construction Research 05 and Construction Design Pack closure gates. RE04 §5 has 24 subjourneys under RE-UX01–18; §11 has RE4-U01–38; Appendix A has 98 earlier acceptance IDs. Keep all 136 source scenarios (28+32+38+38), with separate expected effects even when they share a journey. §9 and Appendix A below assign a gap and test path without changing source numbers. All scenarios are NOT RUN.

| Source | Exact role in this study |
|---|---|
| `TODIR_MULTI_INDUSTRY_ERP_MASTER_PLAN_v1_1.md` §§5,7–10 | R01–10, optional Construction, shared foundation and no premature build |
| `TODIR_REAL_ESTATE_DEVELOPMENT_FIELD_REALITY_AND_UX_RESEARCH_01.md` §§0–6,8–11 | Market hypotheses, real event capture, R01–10, RE-A01–28, 18 task families |
| `TODIR_REAL_ESTATE_DEVELOPMENT_UNIT_INVENTORY_SALES_CONTRACTS_AND_CUSTOMER_LIFECYCLE_RESEARCH_02.md` §§2–13 | Commercial states, evidence, lifecycle changes, T01–16, RE2-A01–32 |
| `TODIR_REAL_ESTATE_DEVELOPMENT_FINANCIAL_OPERATIONS_COLLECTIONS_AND_DEVELOPMENT_COSTING_RESEARCH_03.md` §§2–14 | Financial definitions, F01–27, RE3-A01–38, RE-F1–7 |
| `TODIR_REAL_ESTATE_DEVELOPMENT_OPERATIONAL_UX_DESIGN_RESEARCH_04.md` §§4–13 and Appendix A | GOV01–11, field inventories I/R/D/C/X, 24 subjourneys, RE4-U01–38, Pre-Code Card and seven product gates |
| `TODIR_CONSTRUCTION_CODE_GAP_AND_INTEGRATION_RESEARCH_05.md` §§3–9 | G01–12: common owner extensions and evidence boundaries |
| `TODIR_CONSTRUCTION_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md` §§16–17 | v0.9, G-F1–8 unresolved finance/authority/architecture/pilot decisions |

Current repository governance was reopened at the same pin: root `AGENTS.md` L8–48,64–76,89–131,164–211,250ff; `backend/AGENTS.md` §§1–16; `frontend/AGENTS.md` §§0–1,8,11–13; `.agents/skills/erp-backend-architect/SKILL.md` §§mission/combined boundary; `.agents/skills/erp-frontend-architect/SKILL.md` §§0–5 and permanent gate; `.erp-frontend/profile.md`; `PRODUCT_ENGINEERING_PRINCIPLES.md` §§9–13; `docs/architecture/TODIR_NAVIGATION_ACCESS_UX_ARCHITECTURE_DECISION.md`; and `docs/engineering/enterprise-operational-excellence/NOTIFICATIONS_AND_MY_WORK_ARCHITECTURE.md`. RE04 has pinned supporting frontend references (UX laws, component architecture, Arabic RTL, domain safety, quality gates, commercial/financial vertical guides). Those supporting files were inspected in RE04, not all reread in this increment. The current canonical sector pack is not yet installed under `docs/modules/`; no claim the Agent is authorized to code. Do not assign new module numbers or reorder 30–32. Read current affected owner canonical packs and both applicable Skills in the implementation mission before editing. For decision/analysis changes also load `erp-analysis-architect` and its governing manuals. The lead must record actual reads and resolve documented conflicts in one canonical pack, not treat existing code as authority over documented requirements.

**Product constraints remain hard:** one codebase, one shell; ordinary authorized operation completes directly if all prerequisites exist, approvals only under genuine configured policy or mandatory authority. Record actual late paper, payment evidence, delivered keys or disputed rights without fabricating earlier stages. Recording is not authorization to activate rights, post finance, release collateral or assert title. A missing capability is not a reason to fake a result or send users to Excel. Save a precise actionable exception only if a meaningful real fact exists; assign owner and next action, do not create routine approval backlog. Reuse existing primitives, narrow permissions and Arabic-market vocabulary. No broad refactor, speculative generic module, extra workflow designer or customer-specific fork.

## 2. Source-level gap register — 14 groups

Each group distinguishes what the source establishes, the gap, the smallest proposed change, owner boundary, data/contract checks and test evidence. Source references are relative to the pinned repo; §13 provides links. All design choices are P unless explicitly V. A group is complete as a *research classification*, not code acceptance.

### RG01 — Development hierarchy, unit identity and exclusive rights (N/C/G, P0; R01/R03)

**Verified:** `projects-schema.sql` L5–16 defines Project legal-entity identity/number; L42–57 defines work nodes/tasks. `SalesContracts.cs` L3–15 models generic quote/order lines as quantities, variants and UOM; `SalesService.cs` L132,306 passes stock reservations to Inventory. No sector manifest in full tree. Neither a project work node nor a Sales stock reservation is a property right. RE02 §2 distinguishes hierarchy from availability, construction, financial and delivery state; do not manufacture a floor for a standalone villa.

**Owner decision:** sector register owns development, parcel/land reference, phase, optional building/floor, sellable unit/accessory, bundle membership and versioned characteristics. Link actual Projects IDs via public read capabilities; allow one development to map to multiple execution projects, and outsourced projects without Construction. Use Directory parties for legal seller/landowner where verified; do not infer title from project owner or branch. Define explicit seller authority and territory; legal readiness is separate from release and commercial availability. Import may include non-sellable, partner-allocated and disputed units. Unit codes are stable within authorized development; changes preserve immutable historical ID and signed snapshot. Split/merge supersedes identities only after effective rights and evidence reconciliation; never alter the old signed area silently. No forced SKU or UOM inventory movement; no duplicate project WBS.

**Concurrency design candidate:** `unit_right_slot` (one current effective slot per unit, scoped by tenant and legal entity, with version) plus immutable reservation/contract lifecycle history; reserve target slot(s) under PostgreSQL transaction, verify release and owner authority, consume hold or activate one effective right. Bundle lock order by stable ID; all-or-none transaction; unique key on current effective unit occupancy independent of branch and salesman; all paths including imports/direct signed contract/expiry/transfer/swap share one invariant. Timer expiry must validate state and version, deposit/dispute policy; never auto-release paid/disputed/legally protected booking. Lock order and indexes selected in exact DDL design; no UI lock or cache authority. Reads return current state/version and availability as-of; write conflict gives safe no-buyer-disclosure message and alternatives. Capture conflicting paper in restricted evidence record, not another effective slot. Reconcile cross-entity conflicts explicitly if a physical property is represented under multiple legal sellers; model exclusive seller authority rather than claiming tenant-entity uniqueness alone covers cross-seller law.

**UX/test:** RE-UX01/02/04b/05/11b use existing ListPage/RecordPage, filters and inspector; no generic Inventory menu. List primary; optional floor board same query/read model and accessible list. Seed mixed property types, duplicate codes, unknown area, unoffered units, one optional accessory, simultaneous agents across branches, paid expiry race, swap target loss. Real PostgreSQL parallel requests + two browsers, API denial, correct actual availability after refresh. RE4-U01–03,07–08,21,34. RE-G01/02 and RE-F6 block legal activation freeze. Exact table/route names remain proposed.

### RG02 — CRM, EOI, lead attribution and no duplicate parties (R/C/E/N, P0; R03/R07)

**Verified:** `CrmContracts.cs` L4–17 covers leads, qualification, convert, opportunity, activity; L28–31 opportunity interest with product variant/description/quantity and contact role. `CrmService.cs` L57–72 uses Directory party creation during conversion; L117–125 generic Sales quotation handoff. `crm-forward-fix-conversion-uniqueness.sql` L2 unique lead conversion index. CRM route guards at `frontend/modules/crm/routes.tsx` L34–84. These do not implement exclusive property holds or broker entitlement. CRM customer may exist without contract, EOI may lack specific unit, lead may remain unresolved.

**Decision:** CRM keeps prospect/owner/team/activity and conversion. Sector uses typed source reference to lead/opportunity and property interest (development/phase/unit/filter intent), EOI and booking intent. Add public typed context seam and permission-aware entry to sector offer/hold from CRM; no cross-module internal import. If CRM wants linked unit summary, owner read capability returns safe title/current availability only, with access checks. No authoritative property IDs in free-text interest or speculative custom field required. Directory PartyPicker/Quick Create allowed only with appropriate permission; identity matching uses existing normalized contact/duplicate handling; never assume same phone means same legal party. Broker attribution separate from payer, sales owner and co-buyer. Keep multiple claims with evidence, one authorized effective attribution allocation, no double commission; enforce attribution history across conversion and merge. Direct contract may start with known party and signed evidence without fake lead or quote.

**EOI/payment:** capture no-unit interest and verified payment separately; Payments creates actual unallocated customer receipt/advance per approved role and evidence, link stable receipt ID only once. Unknown sender or broker-reported funds remain evidence/pending under owner contract, not cash. When later selected, reuse same receipt, never issue another for booking. Need sector-to-Payments typed source and approved party/beneficiary semantics RG05/08. Keep independent expirations: EOI validity, exclusive hold and deposit obligations.

**UX/test:** CRM lead search and context return link; known party inherited; only meaningful fields, no mandatory funnel. Existing `CrmPostgresIntegrationTests.cs` L29,444 covers intent of conversion/idempotency tests; new scenario tests direct source, broker conflict and same receipt replay. RE4-U05–08,22,32,34; distinct supplier/buyer/payer under scope; read-only role cannot mutate.

### RG03 — Offers, payment-plan versions and server calculation (N/R/E/G, P0; R02/R04)

**Verified:** Sales quote DTO supports price/quantity and revisions; `sales-schema.sql` L26–55 has quotation/revision/revision-line/acceptance unique constraints. `FinanceBaseContracts.cs` L90–124 provides payment-term schedule/financial context/conversion, rounding/FX. Generic Sales `ConvertQuotationAsync` L82–91 creates invoice draft and may deliver. Source reviewed does not prove support for a signed property plan with variable installments, different conditional milestones, fee components, asset identity and long amendment chain.

**Decision:** one sector offer and plan snapshot, not a second editable generic Sales quotation for the same property sale. Reuse Sales price/quote *patterns* and existing Pricing capability when applicable; preserve catalog price policies and authorized overrides where actually compatible. Sector price version is effective-dated by development/unit/type/release and commercial plan; negotiate only permitted meaningful fields. One canonical signed commercial snapshot: unit and accessories, base price, discounts, price components, booking-credit intent, currency, due rule rows and residual treatment. Support explicit dates, relative calendar intervals, fixed or percentage with documented basis, irregular balloon/handover installments and milestone dependency. Server validates component sums, nonnegative amounts where required, due event and date timezone/business calendar, rounding by FinanceBase context and deterministic final residual; no browser authority or arbitrary formula scripting. Preview yields a version/token/hash with expiry and currency policy. Confirmation revalidates before freezing; stale offer not silently repriced. Quote acceptance by itself does not create legal hold, invoice or payment. Print/share from immutable server result, no misleading cash discount or annualized rate without approved calculation.

**Seam:** proposed read `GetEligibleUnitOffers` and command `PreviewPropertyOffer` → `CreateOfferRevision` → `AcceptOfferEvidence` (optional) → RG01/RG04 hold/signed contract. DTO includes stable source/line references, authorized legal entity, unit/bundle version, effective date, chosen price/plan IDs if meaningful, requested approved override with reason, result schedule rows, separate fees and applied deposit proposal; actor/tenant resolved server-side. Current FinBase payment terms may be reused for simple schedule construction; no automatic assumption its invoice-term dates are the commercial installment model. FinanceBase retains precision and financial-policy source. Explicit plan calculation tests for leap dates, end-of-month, missing event date, rounding residual, fixed/percent total, cash-vs-installment offers, post-sign price change and duplicate conversion. RE4-U04,06–08,17–18,29,37.

### RG04 — Signed property contract, amendments, buyer assignment and unit swap (N/E/G, P0; R04/R06)

**Verified:** generic Sales contract DTOs model one PartyId and generic order/quote; no property contract module in tree. CRM contact roles are not legal co-buyer rights or liability rules. Existing Projects billing in predecessor research uses project customer and charge. Do not force multiple unrelated purchasers into one generic project customer. Source finance guards below constrain change path.

**Proposed authority:** sector contract header + immutable revision/line/component/obligation snapshot + buyer/party role/version + document evidence + lifecycle/change records. Contract number uses governed platform numbering; external paper number separately stored with issuer/scope duplicate check. Co-buyers, payer, representative, legal seller, signatory, assignee and beneficial ownership are separate roles. Ownership shares and liable party(s) must be determined by agreement/approved policy; do not infer debt split from ownership percentages. Snapshot signature date, effective date, recorded date, legal authority and evidence. Keep physical handover, registration/title, commercial effectiveness, financial clearance, open receivable and refund obligation independent. Retain actual signed evidence even if authorization incomplete; prohibit activation or second right where conflict exists. Direct signed entry does not create prior tender/lead/hold history.

**Changes:** before/after preview from authoritative old revision and owner financial references. Reschedule future eligible obligations only; old paid/issued/cheque-covered rows immutable unless owner-approved correction and reallocation explicitly represented. Early settlement: price concession vs cash application separate; never book proposed discount as receipt. Buyer assignment: private payment not developer receipt or price; preserve historical payer and customer statements, establish new lawful obligation only via approved owner transition; remove former buyer access and reminder rights, preserve legally permitted history. Swap: lock original and target rights and all accessory slots, validate new version/availability and refund/transfer intent, keep original effective until atomic commercial exchange criteria met; dependent owner settlement uses durable outcome with effective activation rule. Failure at target lock leaves original unchanged. If dependent finance must precede legal effectiveness, hold target in controlled reservation and return precise pending state; do not release both slots then hope downstream succeeds. Cancellation: separate decision, legal release, receivable/credit correction, refund obligation and actual refund. Returned unit may remain blocked until approved release; resale is new effective right with old history, not overwrite. Area change, successor after death, co-buyer change, late evidence use typed amendment/evidence with authority; no unsupported automatic transfer or penalty.

**Boundary:** RE-G01/02/03 and RE-F1/3/5 remain open. Set effective rules from actual signed sample and lawful country policy before code; no generic legal-fee default, no automatic sale upon uploading paper. Unit/contract changes cannot directly mutate finance owner tables. Exact legal authority and effective order require design freeze; user can record genuine pending/disputed fact with owner reason, no fake approval workflow. RE4-U07–08,17–21,27,29,37. Tests: two buyers and payer, direct signature conflict, private transfer350k never company cash, approved carry300k from 1.2m to1.5m leaves1.2m, target race, cancellation refund and re-sale, former portal/notification access denied. Keep old snapshots as-of audit; no global update of contract parties, price or schedule.

### RG05 — One receipt, multiple applications, contextual collection (R/C/E/G, P0; R03/R05)

**Verified:** `PaymentsService.cs` L442–449 resolves FinBase context at posting date then completes payment; L456–490 permits completed CustomerReceipt/CustomerAdvance/SupplierPayment/SupplierAdvance and up to 50 lines with idempotency, locates one payment open item, validates same party/currency/direction/target, delegates Subledger while payment locked. `SubledgerContracts.cs` L83–97 supports application lines with expected versions, dates and actor; `SubledgerRepository.cs` L1320–1335 enforces control context/polarity and FX guards. `subledger-schema.sql` L97,105–125 has source unique index and application batch idempotency. `receive-payment-dialog.tsx` L49,116–129 has UTC-derived date, create→complete; ApplyPaymentDialog L32,99–110 builds one-line request. No claim all API errors or transaction participation tested. Payments has generic receipt balance, Subledger has owner open-item applications. This is not equivalent to allocation of a cash receipt to an unissued *commercial* obligation.

**Decision:** enhance existing Payments entry and apply form via sanctioned public export, open from customer/contract/collections row with inherited party/entity and suggested target. One real receipt, one cash movement and owner-defined actual posting. Backend source command (or durable typed operation using existing command/recovery facilities) returns original payment identity + completion outcome + application results. Deterministic occurrence key created once; step keys stable; duplicate same payload replays result, changed payload conflicts, second genuine equal-value receipt has different occurrence. Browser must not sequentially retry create blindly after complete/apply failure. Preserve actual payment and available unapplied balance; if allocation fails/stale, show receipt saved and why, offer retry remaining selection using same receipt. Date from authorized business clock/context, not UTC substring; actual received, posting, value/application dates distinct where needed. No automatic application to other legal entity/party/control/currency. Preserve existing valid FX behavior in Subledger; do not force unsupported cross-currency via Payments route.

**Commercial/financial linkage:** sector owns obligation IDs and *commercial attribution* of actual receipt/credit; it does not own independently spendable customer balance or parallel AR. Introduce typed reference between obligation revision/component and owner open-item/schedule ID where legally issued; payment application results reference owner application IDs. For unissued obligation, owner credit/advance remains financially available under policy; commercial attribution is a reserved/use-tracked attribution of that credit, not actual AR application or a duplicate financial debit. Freeze concurrency rule: owner availability and remaining commercial amount protected by owner transaction/typed reservation, not two independently spendable pools. When invoiced, convert the same attributed credit through owner application exactly once; release/reverse attribution only through actual owner settlement/reversal. Distinguish unapplied financial credit from commercially earmarked amount and unassigned commercial receipt. A partial application must report actual applied lines and unresolved rows; don't claim whole operation atomic if owners commit separately. If future credit-reservation seam is absent, keep evidence and block unsupported earmarking rather than simulate financial truth in sector. RE-F1/3 need exact owner API and approved accounting vectors for this seam.

**Example oracle variants kept distinct:** F01 1.2m price, down240k with20k booking credit, paid290k (incl50k first issued80k), open30k, contractual future880k. F03 one100k receipt, A30k/B80k due, allocate30k/60k, unapplied10k, B20k remains. F04 *different fixture* A/B80k each, allocate50k/40k, remainder30k/40k plus10k unapplied; reject50k allocation to A30k in F03. F05 unallocated80k then60k attributed/20k remains, no new money. Provider100k gross/98k payout/2k fee per approved policy, separate gross, cash availability and fee. Owner reversal of a wrong allocation does not reverse actual receipt unless money reversed. Never book duplicate amount for broker payment or third-party payer; RG08 deals with authority. Standard `Payments` source guard remains.

**Regression:** `PaymentsPostgresIntegrationTests.cs` L209 unallocated bank-originated receipt, L394 concurrent completion, `SubledgerPostgresIntegrationTests.cs` L360 stale suggestions/L381 FX/L430 rollback, tests named in §12. Extend backend tests for stable intent create/complete/apply, 50 row limit, partial result and reload, concurrent caps, allocation to multiple contracts same party, actual payment and owner entries once, correct reversals and no cross-party apply. For more than 50 targets, bounded owner-authorized batch with explicit residual/outcomes; no transparent client chunking pretending atomicity. UI RE4-U09–12,16,29,35–37. Use actual owner statement and journal/open items verification after last change.

### RG06 — Physical cheque instruments, bank evidence and treasury (E/R/G, P0; R05)

**Verified:** `payments-schema.sql` L65–96 payment record uses required payment account, payment/posting/value date, business and reconciliation state. Payment method allows Cheque (L59). `PaymentsRepository.cs` L1371–1386 reads draft/pending cheque payments as in-transit; `BankingService.cs` L132–135 projects those via `IPaymentChequeReadCapability`. Banking owns reconciliation/matches and forecast operations (L61–89); `banking-forward-fix-settlement-lifecycle.sql` has scoped statement-line reference/index for provider settlement. These sources do not demonstrate a complete instrument lifecycle. Earlier RE03 reviewed manifest/Payment DTOs at earlier pin; no proof of all latest banking DDL or endpoints beyond reopened portions.

**Owner extension proposal (shared across sectors):** Payments owns one canonical cheque instrument identity and custody/event lifecycle, independent of payment completion and bank reconciliation. Incoming and outgoing, actual issue/receipt, drawer/payee, masked account/bank, instrument number and maturity, amount/currency, evidence/file, legal entity, current physical custodian, presentation/collection/return/replace/cancel facts. Instrument references to obligations many-to-many coverage under authorized policy; intended coverage not cleared cash or automatic discharge. Banking owns statement evidence, presentation/deposit/reconciliation context and actual bank position; ledger/subledger effect governed by approved instrument recognition policy. Never create a bank transaction just because paper received, matured or deposited. Separate cleared/payment/financial application states (some legal policy may recognize instrument earlier in different account; cannot label as available bank cash). Deposit batches and per-instrument outcomes; two of three clear independently, failed item remains open. Replacement keeps original and replacement link; reversal applies only the actual original financial effect if any. No deleting paper or editing previous face amount/date. Mask instrument identifiers and scan attachments; restrict batch print/export and physical-custody moves. Bank reconciliation references same instrument/payment once; statement matching must not create duplicate payment. Handle outgoing supplier/contractor cheque using same owner, not a new RealEstateCheque or ConstructionCheque table. Instrument vs invoice schedule timing explicitly separate.

**Design gates:** RE-F2 exact banking/Payments DTO, DDL, capabilities, role, evidence, semantic ledger vectors for custody/recognition/presentation/clearance/bounce/return/replacement and FX. Do not widen generic completion endpoint to treat pending paper as cleared. Derive current state from owner facts; proposed states not existing enums. Batch entry 20 rows and bounded import use shared dedicated form/grid, per-row errors and stable keys; actual receipt may be captured as instrument without invoice link, then later coverage. Source/response must allow same batch replay to return existing items. Existing `BankingPostgresIntegrationTests.cs` L142 replay, L220 many-to-many reconciliation, L299 client book balance rejection, add instrument-specific tests not assumed present. F09–12 and RE4-U13–15,29,34–37: 20/40/60k only first/third clear80k; remaining40k outstanding; outgoing and incoming replacement, old cheque not resurrected; simultaneous clearance and return deterministic; bank lines once. No financial posting until RE-F2-approved vectors.

### RG07 — Canonical billing source, tax, ledger and recognition (E/N/G, P0; R04/R05/R08)

**Verified source:** `InvoiceSourceRequestMapper.cs` L18–30 allows direct/sales/purchasing/pos/projects/service and requires trusted direct provenance; receivable directions limited by source. `invoicing-forward-fix-service-source.sql` L9–11 and later `invoicing-forward-fix-z-direct-source.sql` L9–12 show source constraint evolution; latest *inspected* direct-source migration excludes real estate. `invoicing-forward-fix-zz-owner-source-contract.sql` L1–16 explicit `UnknownLegacyOrigin`, `ConfirmedSource`, `ConfirmedDirect`; L18–31 source change marker with RLS. `InvoiceAccountingFactTypeResolver.cs` L8–16 maps invoice/credit/debit notes by direction. `InvoicingService.cs` L305–380 replays finalization, validates preview, posts Ledger and creates scheduled open items in same coordinated transaction, then finalizes invoice. This proves a seam, not production property recognition. `SubledgerContracts.cs` L59,191–192 scheduled open items do not justify posting future commercial installments as AR.

**Proposed single path:** sector signed revision/eligible legally billable obligation → typed, trusted source capability `real-estate-development` (identifier proposed; use registry naming at freeze) → Invoicing creates canonical source draft/finalization under required tax/ledger policy → Subledger issued schedule items → actual Payments applications → sector receives source result/owner projection. Choose **explicit source extension**, not generic Projects invoice adapter or fake Sales order, because property obligation identity and multi-buyer/correction history belong to sector; this differs from the Construction Pack's selected client certificate→Projects bridge. Do not provide two issuance paths for the same economic obligation. Existing source allowlist, database constraints, trusted caller provenance, source validation, stable source document/line/purpose key, uniqueness, correction references, permissions, OpenAPI and source-aware downstream Analysis/Tax/report consumers must change consistently. Review complete latest forward migrations and bootstrap sequence; do not edit already deployed migration destructively. Only authorized owner source can create sector-sourced drafts; alternate entry linked to same source or explicit duplicate rejection. Manual unrelated invoices remain supported without claiming property provenance. No rename of old source identities. Unknown legacy origin stays unknown unless independently verified.

**Accounting gate:** selection of when unconditional AR exists, advance/contract liability/asset, revenue timing, cost of sale, financing component, maintenance deposits, tax and credit/correction handling depends on applicable accounting standards and local contract/authority. Current invoice posting fact is not proof of correct developer accounting. Finance/Accounting/Ledger/Invoicing/Tax approve specific vectors; may require new semantic fact mapping or separate revenue recognition owner command. If approved rule does not align with generic invoice-generated AR schedule, extend existing owner contract in one source path; never post both invoice and standalone scheduled AR for the same right. Store contract obligation IDs and owner effect references; use owner's frozen tax/payment terms/FX and period checks. No fake service SKU or tax code; use supported non-stock commercial line and typed classification only after validation. No recognition from signed price, cheque, bank cash, physical delivery or unit sold status alone. No new general ledger or hardcoded local rates. Real estate commercial schedule remains distinct from invoice payment terms and aging.

**API candidate:** `PrepareBillingIntent(contractRevision, obligationIds, legalDocumentPurpose, expectedVersions, occurrenceKey)` returns eligibility/owner issue refs (not journal); source draft returns `invoiceId`, source version, provenance, blockers; finalization owner returns `journalEntryId` and open items; event/result recorded by sector idempotently. Partial obligation billing cap and credit corrections must have source allocation uniqueness and preserve prior legal documents. Verify reverse after partial payment by owner credit/application path, no mutation of finalized entries. Gated effect `policy_required` if RE-F1/5 not signed. RE4-U07,09,17–21,25,29,37. Test true atomic invoice + GL + AR and replay after commit, direct-source spoof denied, same source via alternate route cannot bill again, rejected tax/period leaves no phantom item, credit note after actual receipt not duplicate refund. Existing `ProjectsCrossModuleAcceptanceTests.cs` L688 demonstrates project invoice test pattern, not property eligibility.

### RG08 — Third-party settlement, refund, assignment and restricted recipient (E/N/G, P0; R05/R06/R07)

**Verified:** ordinary Subledger same-party/direction/control restrictions RG05; Payments completion requires actual payment account and valid direction/type; `SupportOwnerHandoffContracts.cs` L12,25–29 defines refund-review capability, not a refund commitment/payment or property cancellation. Existing payments refund tests include eligibility (L1051), but cannot infer cash-out history or legal refund authority from request. Shared Construction G05 and G-F1 already cover direct owner payment and custody AP; do not solve them differently here.

**Design:** capture actual payer, contractual beneficiary/liable party, payee, actual recipient/collector, role/authority and evidence. Distinguish: (a) verified third-party sends money into developer account for approved customer; owner receipt records actual payer reference and approved beneficiary, same-party application after authority; (b) broker/agent holds cash — actual receipt by intermediary, separate obligation/remittance evidence under approved rule; not developer cash; (c) buyer pays transferee/lender on assigned claim — authorized discharge/remittance, no developer treasury movement merely from claim settlement; (d) private old/new buyer transfer — not developer cash or sale; (e) custody/vendor/owner-direct payment from Construction uses same finance settlement contract only where semantics match. Existing supplier bill settlement not new expense; ordinary application guard never weakened. A typed noncash/third-party settlement command with legal basis and actual source/role, balancing owner effects, immutable links, reversals and FX must be approved by finance/legal. Unknown/unverified evidence stays pending classification, with precise owner and next action; not a fake receipt or cashbox.

**Refund:** cancellation/admissible fee/transfer creates proposed obligation under approved policy; distinct committed refund liability/reference and payable/credit owner; actual payout via Payments to authorized beneficiary/account, partial payout and residual, prior fees/provider limits per owner. No forced refund by same method if legal/owner rule permits a different actual method, no invented original payment to bypass provider eligibility. Refund paid cannot exceed authorized outstanding amount or original recoverable funds; separate valid cancellation compensation if required by policy. Lawful refund recipient may differ only with authority; reject unauthorized destination and duplicate return. Example reservation20k, lawful hypothetical2k fee, 18k refund due,10k actually paid,8k outstanding. No statutory default fee. Unit release determined by commercial/legal rule not a UI checkbox. Cross-party assignment may require owner transfer/novation/settlement, not open item party update. Preserve old statements, refund eligibility and recipient authorization. RE-F3/5 and G-F1 freeze approved journals and exact owner capabilities, including closed-period reversal, partially applied credit and lender remittance. RE4-U05,12,19–21,26,29,37.

### RG09 — Commission eligibility, AP/payroll settlement and clawback (N/C/E/G, P1; R07)

**Source boundary:** CRM lead attribution/owner/team/activity verified RG02, Directory party and HR/Payroll roles inherited from manifests/prior research, no direct current source verification of commission payout or payroll-specific earning type. No property commission authority shown in scanned manifests/DTOs. Do not infer entitlement from salesperson owner field. Existing Purchasing/Expenses/Payments and Payroll can be candidate owners for payable/payout but exact current APIs/semantic mapping require follow-up.

**Decision:** sector owns signed broker agreement/rule version, eligibility event references, attribution split and entitlement calculation. Potential → eligible/earned under actual agreed trigger → payable or payroll earning according to approved policy → settled through actual owner → correction/recovery. Trigger can be actual signature, cleared amount or other verified agreed event, never assumed from booking; avoid double counts across installment applications, replacement cheques or repeated CRM conversion. Co-broker split sums and cap validated; old attribution and rule version retained. Broker company is Directory party; employee is HR employee, payroll owner; no external broker account required. Separate commission from unit-price or buyer receipt; cannot silently subtract from customer cash or create expense at both invoice and payout. For approved external earned amounts use single payable/settlement owner path; for employee use actual approved payroll earning capability (U until inspected); no fake vendor invoice, no generic payable creation without evidence. Record clawback entitlement and actual recovery separately; recover with authorized owner credit/offset/payout mechanism; never negative cash solely because contract cancelled. RE-F4 and RE-G05 legal/finance gate, exact policy and owner mapping required. F13 staged24k, first12k split60/40 =7.2/4.8; second condition triggers once; F14 recovery12k, actual5k, remaining7k. Verify no broker disclosure to ordinary salesperson, no duplicate benefit when two claims compete; scoped manager exception work not approval per routine deal. RE4-U22,29,37.

### RG10 — Project cost, procurement, custody, material and allocation (R/C/E/N/G, P0/P1; R08)

**Verified:** `ProjectsContracts.cs` L13–38 typed source cost writer/reader and commitment ingress; `ProjectsRepository.cs` L297–341 persists source references and corrections, caps actualized amount to commitment. `projects-schema.sql` project/work nodes scoped; earlier Construction RG equivalents G01/02/03/06/07/10 establish owner seams; source code for every expense/material/payroll/asset case not reread here. `ProjectsCrossModuleAcceptanceTests.cs` names L134 expense, L453 inventory issue/reversal, L844 supplier invoice actualization, L1257 canonical reconciliation. These are test definitions, NOT RUN. Projects own incurred facts, commitments and EAC projections, not legal property identity or statutory real-estate WIP policy.

**Decision:** existing Purchasing supplier orders/service costs/invoice, Expenses cash site expense and custody, Inventory owned materials issue/return/valuation, Payroll labor cost, FixedAssets equipment usage/depreciation where applicable, Construction certificates when entitled, feed Projects under typed source authority. For outsourced construction use ordinary vendor service/commitment/finalized supplier bill; no mandatory internal Construction module or fake stock receipt. Reuse common G01–07/10 improvements once (project/task/cost category context, direct allowed expense policy, custody/AP settlement, non-owned goods distinctions, genuine PO invoice number, safe retry, no duplicate payroll/depreciation). Preserve physical receipt vs performed work vs actual cost vs paid separate. Land held for ordinary sale is not automatically FixedAssets; owner Accountant determines classification. Cost incurred120k, paid100k, AP20k under fixture: actual120k once. Existing Projects commitment actualization caps should be preserved and extended only for approved legitimate change; no hidden clamping of overrun to zero cost. Unallocated or unresolved owner event visible, not silently dropped.

**Sector allocation:** versioned allocation policy and run referencing authoritative accepted source cost facts (not copying invoices or journal tables), direct cost link and shared pool membership, eligible unit set and frozen driver weights/denominator, as-of/currency/context, rounding/residual, source totals and unallocated amount. Deterministic distribution, e.g. area or explicit approved driver; total allocated + unallocated = eligible source pool; weights >=0, positive denominator or unresolved; direct assigned once, common pool cannot be double used through alternate runs; corrections produce version/delta and owner source lineage. Store run identity and source versions to prevent stale approval. Sold and unsold unit treatment, land JV, period changes, borrowing costs, cost-of-sale and capitalized vs period classification require RE-F1/4 finance. Sector run is management allocation projection, not another statutory cost ledger; approved Ledger/Accounting postings only by owner, no automatic cost-of-sale from sale/hand-over. Financial and management margin distinguished; price minus allocated cost is not statutory profit. F16 900k shared with area100/200 →300k/600k +50k/80k direct=350k/680k; correction -90k →320k/620k, total940k. Original and delta remain visible. F20 1m actual+1.2m open+0.5m uncommitted ETC=2.7m; inclusive ETC1.7m yields same. No sum of pool + allocations; committed, incurred, paid and forecast separate. Missing driver, disputed classification or owner unavailability is incomplete, not zero. Future physical subdivision preserves historical denominator.

**Interfaces:** read source facts through `IProjectCostFactReader` (currently ListAsync; bounded/paginated/scope behavior to verify), prefer new owner query with legal entity/source versions/as-of if needed, not direct schema SQL; typed allocation read reference for Analysis/Accounting, approved posting intent with run/version/correctionOf and source refs. Cost entry opens existing owner public form/context; sector dedicated allocation DocumentPage only; no cost posting form clone. New tests for source replay, invoice/issue payment double counting, correction, direct/allocated separation, residual cents, missing denominator, sold-unit history, optional Construction disabled, closed period, role scope. RE4-U23–25,31,37; align G-F4/5/6 and RE-F4. Exact statutory account mapping remains open.

### RG11 — Cash forecast, restricted funds and assigned rights (R/C/E/N/G/D, P1/P2; R05/R08/R10)

**Verified:** BankingService L87–90 forecast version/item/read operations and L61–79 reconciliation; RE03 previous manifests show Banking forecast and Planning scenarios/budget-control/actual facts. Current whole Planning forecast implementation not audited. No proof of property financing portfolio accounting. Source ability to create forecast item does not imply ability to count assigned rights or bank-restricted availability correctly.

**Decision:** existing Banking owns actual treasury position, bank/settlement account and cash forecasting; Planning owns scenarios, assumptions, budgets and cross-owner actual refresh. Sector provides contractual schedule/rights/expected receipts and project cost/commitment context via bounded versioned source adapter. No new treasury account or cash forecast engine. Actual cleared available cash vs restricted cash vs unapplied/assigned collection vs expected cash vs undrawn facility separate. Forecast each occurrence by stable source identity/coverage and date/priority/probability, merge schedule, recognized AR, instruments and forecast receipts without double counting same claim. A claim supported by a cheque does not add a second cash forecast line; overdue and future installments separate and no silent assumption of collection date. When a financier buys/receives rights, record assignment scope, effective date, nominal claim, owner/beneficiary, actual proceeds and remittance obligation/source; legal/finance decide derecognition vs financing and restriction classification. Never treat all transferred-right receipts as developer money. Proposed RE-F5 extension through Banking/Accounting/Subledger owners, not independent financing GL. F23 2m usable cash vs15m outflow no other flows →13m gap; F26 assigned1m, 850k actual proceeds and100k customer direct to transferee, no duplicate100k developer cash, no assumption gain/loss/derecognition. Label scope/date/source coverage/assumptions. Portfolio projection uses authoritative owner result. Advanced securities issuance, mortgage lending, tranche waterfall, lender portal, automatic regulatory integration deferred unless pilot requires; then block unsupported pilot or formal scope expansion, no commercial misrepresentation. RE4-U26,31,37; RE-F5 and shared G-F4. Need actual Banking/Planning adapters, restricted bank account policy, snapshot/forecast identity and tests before pack freeze.

### RG12 — Handover, documents and after-sales (N/R/C/E/G, P1; R09)

**Verified:** SupportContracts L5 create case with party/contact; L14–27 metadata site and requester identity; L33–34 generic source reference request. `SupportOwnerHandoffContracts.cs` L18–36 typed Sales/Payments/CRM handoff seams. This does not establish real-estate source allowlist or unit-level privacy; inspect owner authorization and portal endpoints before implementation. PlatformContracts L21–30 verifies ready files under owner resource and signed upload/download; L34–38 platform approval version contract. Projects workspace source L123,238–251 contextual tabs, financial summary. No legal possession event proved.

**Decision:** sector owns readiness and handover occurrence/checklist, legal authority and actual date/recipient/conditions/evidence. Read Project execution readiness and contractual finance clearance from owners; no compulsory paid-in-full when agreement permits future installments. Distinguish appointment, physical keys delivered, financial clearance, formal possession/title/registration and defects. Capture actual keys delivered before recorded clearance as truthful exception; no fabricated clearance/title or revenue. Contract allows future300k → handover can be authorized while future remains. File uploads through existing Platform verified references (quarantine/scanning and scoped access); no raw public storage path or copied identity scans. Typed `UnitHandoverEvidence` and owner refs with immutable history; no automatic support closure or warranty entitlement. Support/Service existing owner case with unit/contract context through public typed reference; ordinary issue create once, display owner case outcome. Extend source reference validation and scope mapping if unsupported; actual owner must authorize case access/attachment; former buyer access revoked on transfer while lawful history retained. External customer portal not necessary for internal operation; if used, current legal contract/party/site relation checked, no broad exposure to subsequent buyer or unrelated unit. No new support table, lease/facility/community billing. RE4-U27–28,29,34,36–37. Test actual support case idempotency, no double case from handover+support, former buyer denied, attachment token restricted, future obligations unchanged, no automatic recognition; existing support-real-stack specs named in §12 are not evidence of property context.

### RG13 — Statements, worklists, reports, analysis and opening migration (N/R/C/E/G, P0/P1; R05/R10)

**Verified:** SubledgerContracts L122–124 party statement query and lines with effective/posting dates/source; L201 settlement summary. `subledger-schema.sql` L37ff source schedule and unique index; `SubledgerPostgresIntegrationTests.cs` L173 historical aging with reversals, L649 opening batch and L733 control totals tests. ProjectsService previous findings financial summary (RE03), current Projects typed cost facts. Banking and existing Support/CRM pages available, but no property contract statement API/portfolio demonstrated. No assumption existing analysis source understands sector labels.

**Statement:** sector read-only composition of current/historical effective contract revisions, contractual due by component, legally issued invoice schedule/open items, actual receipt and attribution/application, instruments, outstanding refund, assigned beneficiary, evidence and owner links. Keep financial AR statement and contractual schedule as separate bases; date/as-of, currency, definition, source status. Never add open AR and the same contractual due twice; do not relabel future as overdue AR; maintenance receipt distinct from property price; gross cash and restricted/net proceeds separate. Same-party across contracts requires explicit owner source refs; avoid free-text matching on customer/unit number or only first page. Data source missing, stale or permission-restricted → distinct unavailable/partial, safe permitted totals only, no silent zero. Print/export from same scoped owner result, not browser reduction of paged rows. Drill-through preserves filters and permission/lifecycle. Portfolio sold count as current effective rights, cancelled/resold history separate; revenue and margin only authoritative approved basis. For future recommendation/decision UI read Analysis canonical pack, backend/analysis skill and source evidence contracts; no duplicate analysis engine.

**Collections worklist/My Work:** contractual due and financial open, coverage by instrument and collection recipient shown separately; only authorized actions with owner scope, actual due, latest version. Routine worklist from sector read projection (not generic task table); same existing ReceivePaymentDialog with context. Existing EOE architecture document L5–24 and L28–42 describes bounded owner-derived My Work and durable notifications, distinguishes business approval from read/ack. Its first slice Purchasing; don't infer generic deployed adapter. Use optional owner adapter only after verification, not new task platform. Genuine exception owner and resolution state; no mandatory queue or invented approval. No alerts based on stale/old buyer; notification details minimized and authorization rechecked at open; no default external WhatsApp/SMS/native push. One stable occurrence per recipient/policy version.

**Migration:** staged upload, source row identity, preview mapping, source totals by contract/component/currency and actual owner, date cutoff, effective rights and outstanding instruments, historical receipt summary vs actual opening AR/credit/cash/GL. Existing Subledger owner opening path and Banking reconciliation reused where valid; sector commercial history not reconstructed as historic invoices/payments. E.g. 290k historical aggregate and30k opening AR plus actual pending instrument under fixture; no historic receipt recreation. Validate duplicate rows, overlap and currency, unit authority, signed evidence, formulas/cached spreadsheet values, inconsistent totals; mark unresolved, no implicit zero. Import authoritative owner balances once through approved opening batches, source trace id and exact result links. Batch atomic per owner or clearly per-row, durable cross-owner checkpoint with expected/actual differences; cannot mark ready if partial/failed. Repeated source replay yields same outcome, not new sales/receipts. Daily bulk operations distinct from migration wizard. Need inspect actual Ledger/Inventory/Banking opening APIs and rollback/period policy at freeze; no SQL mass insert into other module tables. RE4-U16,29–31,34–38. Add tests for scope-sensitive reports, legacy overlap and replay, future vs AR exact, restricted total and source gap, historical statement after swap and reversal.

### RG14 — Shared platform composition, context, security, retries and operational UX (R/C/E/G, P0; All)

**Verified:** current root/area manuals, frontend Skill, navigation decision and platform contracts §1. Existing EOE My Work architecture defines first slice bounded adapter, not generic queue. `frontend/modules/crm/routes.tsx` L34–84 and Projects workspace L123/238–251 show task route and record tab patterns. `frontend/components/primitives/combobox.tsx` L58,566–581 supports onCreateNew; `frontend/components/grid/use-fast-grid-navigation.ts` L11–13,37–86 supports keyboard progression/save/add row; `frontend/components/forms/draft-storage.ts` L23–87 uses sessionStorage and clear. These primitives do not prove safe financial retries, persistent offline posting, or context injection for every owner form. Earlier RE04 pinned review of destination/command palette/network state sources retained, not new runtime evidence.

**Foundation decision:** existing entitlements, activation lifecycle, module registry/navigation and authorization, files, approval, numbering/audit, transaction/outbox/inbox capabilities. Define minimal industry profile mapping as composition metadata and dependency preview/activation only; do not build new Industry Foundation runtime framework unless shared design proves necessary. Tenant can have both activities, branch/legal entity distinctions preserved; industry choice not an authorization grant, no auto license bypass or destructive deactivation. Required owner capability closure checked; optional Construction/Support etc only where product scope/entitlements allow. ReadOnly/WindDown retain permitted history and deny mutations in UI and API. Module hard dependency DAG must be acyclic; sector consumes owners via shared contracts/events, owner never imports sector implementation. Existing owner capability not usable just because name present; exact manifest amendments and DI registration/activation order to freeze. No hidden cross-schema reads/writes or new message bus. RLS plus legal-entity/project/record/branch scoped authorization; global tenant identity from authenticated session, never supplied by client; narrow route discoverability, no unconditional fallback. Stable backend source ownership proof for all cross-module commands, effective access state from registry; no raw IDs exposed to users or URLs that bypass guards.

**Retry/freshness:** every multi-owner operation has durable occurrence identity, input fingerprint, expected versions, correlation, per-owner step/result (committed, pending confirmation, rejected, correction required), safe next action and provenance. Use existing transaction coordinator for genuinely same-transaction facts; external effect or independent owner transaction use durable outbox/inbox/result/reconcile. A browser promise chain is not a transaction. Existing valid first fact must survive later failure; retry only unresolved step, no auto-delete valid posted record. Unknown outcome resolved by source/idempotency lookup, not repeat create. State distinguish unsent local draft, saved evidence, committed owner action, actual applied/cleared, legal effective, partial, rejected/stale and blocked. Inherit session context; no reselect single authorized company/branch; only meaningful legal entity/record scope. Query keys include actual response scope, bounded lists, post-commit invalidation, authoritative version checks; volatile exclusive rights `PostgreSQL/API only` candidate until measurable cache design, no browser Redis. Scope switching clears protected data and prevents stale request writes; unsaved draft safe only within valid session/scope and existing policy, do not persist credentials or confidential scans. Offline full financial posting deferred; safe draft/reconnect/retry mandatory. RE4-U11,32–38. Real runtime evidence required after final code; code inspection only here.

## 3. Ownership and integration map — one fact, one owner

This map is the proposed target ownership, not a registry of already callable methods. Existing owner entities must be used through their published contracts. Store typed external references and result status in the sector; never replicate owner financial balances as an independently mutable amount. Owner may publish a bounded authorized projection where direct runtime read is inefficient. The source version and as-of date remain part of the projection.

| Fact or operation | Authoritative owner | Real estate contribution | Explicit prohibition |
|---|---|---|---|
| Party identity, contacts and roles | Directory | buyer/seller/payer/beneficiary references, signed role snapshot | duplicate customer table or free-text identity as FK |
| Lead, opportunity, activity | CRM | typed interest and attribution reference | separate lead CRM, fake lead on direct contract |
| Property identity and exclusive rights | Real Estate | unit, bundle, seller authority, hold, right slot | inventory reservation, fake SKU, branch-only uniqueness |
| Ordinary quotes/order fulfillment | Sales | link where a genuinely independent ordinary sale occurs | automatic property sale through stock order |
| Property offer, price and signed terms | Real Estate | effective versions, server plan, contract amendments | simultaneous editable generic quote and sector offer for same sale |
| Monetary context and exchange rate | FinanceBase | commercial calculation input and snapshot refs | local hardcoded rates or JS authoritative totals |
| Legal billing document and tax | Invoicing / Tax | one trusted source intent, obligation/line references | spoof provenance or issue alternative duplicate invoice |
| Financial receivable/payable and application | Subledger | legal obligation-to-owner source mapping; allocation evidence | editable sector AR balance, cross-party ordinary apply |
| Actual payment, refund, cheque custody proposed | Payments | payer/beneficiary intent, contract reference, actual owner result | second receipt/cashbox, count paper as bank cash |
| Bank statement, reconciliation, treasury | Banking | instrument/source/forecast references | copied bank ledger or automatic deposit clearance |
| Journal, reporting and periods | Ledger / Accounting | approved source/recognition intent only | auto recognition based on sale, schedule or keys |
| Supplier PO / service bill workflow | Purchasing / Invoicing | development/project/task context | fake inventory receipt, duplicated supplier cost |
| Employee expense/advance | Expenses / Payments | inherited project context; shared owner extension | duplicate custody ledger or expense at settlement |
| Owned materials and valuation | Inventory | development source/consumption links | unit as stock, count non-owned material as owned |
| Project fact, cost, commitment, EAC | Projects | property hierarchy links and approved allocation pool source | duplicate project register, sum payment plus invoice cost |
| Unit cost allocation | Real Estate (management allocation) | frozen policy/run and source lineage | posting statutory WIP/COGS without approved Accounting path |
| Employee/commission payment | HR / Payroll / approved AP owner | broker/employee eligibility and split evidence | fabricated bill or payroll earning, duplicate payout |
| Handover and legal/property evidence | Real Estate | actual occurrence, checklist, related support ref | equate possession, title, clearance and recognition |
| Case/service | Support / Service | authorized context reference | parallel tickets or old buyer access |
| Actual cash forecast/scenario | Banking / Planning | versioned expected receipts/commitments/rights source | double forecast claim, second treasury engine |
| Identity, entitlement, activation, authorization, files, audit, numbering, approval | Existing Platform owners | registered module/permission/source/policy metadata | second security/approval engine, implicit license grant |

### 3.1 Single source of truth in storage and read models

Proposed sector persistence groups, to be translated into physical DDL with repository conventions in the canonical Design Pack. Each is a business aggregate or association, not a mandate for a generic engine. Use scoped primary/unique/foreign keys, RLS and force-RLS, immutable source references, optimistic versions, actual event/effective/posting date distinctions, and existing audit/numbering/idempotency patterns. Foreign ownership validation through owner capabilities; no direct cross-owner writes or direct SQL reads. The exact naming and migration order are not frozen. A new physical table must have a documented authority and query use; avoid duplicating existing owner data just to simplify UI.

| Proposed logical aggregate | Required identity / constraint | Core queries / correctness |
|---|---|---|
| Development, parcel, phase, building, floor, unit, accessory, unit revision | stable identity, unique scoped code, optional hierarchy levels; seller/release evidence, valid parent and effective version | filtered unit search by actual scope/status/type/area/price; no N+1 loading whole project |
| Exclusive right slot + reservation/right history | one current eligible right per unit under validated seller authority; bundle atomic, version and expiry policy | transactional occupancy lookup; available list is indicative; activation authoritative |
| EOI and attribution evidence | stable source lead/party/reference, optional unit, immutable source events and effective allocation | no unit invented before selection; conflicting referral visible to authorized owner |
| Offer/price/plan revision and plan row | stable revision, component totals, frozen dates/basis/rounding, one accepted source | compare offers without committing hold; signed old terms unchanged |
| Contract, revision, party role, obligation and component | one effective rights binding, immutable signed snapshots; stable obligation IDs and changed lineage; shares/liability separate | customer/contract search, as-of version, due/milestone and buyer rights checks |
| Amendment/assignment/swap/cancel | prior version, legal effect date, reason/evidence, original and target rights, unique operation | before/after preview, no original right loss on target race, pending effect explicit |
| Owner effect link and commercial attribution | source revision/obligation ID + owner/record/source schedule ID, occurrence and payload fingerprint, owner version/outcome | no duplicate issuance/receipt application; same credit not usable twice; owner cap and reconciliation |
| Refund obligation/reference | separate authorized liability and payout owner refs, beneficiary, amount, status and cap | partial refund and outstanding evidence; no bank cash without actual payout |
| Commission agreement/version, entitlement and recovery reference | unique trigger occurrence and allocation, approved rule/cap, source event and actual settlement reference | potential/earned/payable/paid/recovered separately, no duplicate earnings |
| Cost pool/source membership, policy/run/line allocation | immutable source fact/version and eligible scope, denominator, exact sum/residual, correction link | direct+shared reconciliation, preserve historical sold-unit basis; no duplicate pool usage |
| Assigned-right/recipient authority evidence | scoped claim slice and effective rights/recipient version, owner funding/remittance references | prevent duplicate coverage and misreported cash, no statutory posting by sector |
| Handover and defect evidence | actual occurrence, authority, checklist, authorized evidence reference | actual date, independent clearance/title, linked Support case |
| Opening import batch/row and outcome | stable batch/source-row identity, cutoff, hash and owner result/status | validate/control totals, retry only unresolved, no fake historic transactions |

The cheque instrument, treasury reconciliation, AR open items, journals and actual expense advance applications are **not** new sector tables. They are owner extensions where gaps require. A lightweight derived list/statement projection is acceptable only with source version/coverage and reconciliation evidence; it cannot serve as authority for a mutation. Do not introduce a generic entity-attribute-value model, arbitrary pricing formula runner, universal source-state engine or plugin system.

## 4. Proposed integration contract and effect ordering

### 4.1 The composite action is a business command, not a browser saga

Logical envelope (names illustrative, not a current DTO): trusted authenticated actor/membership/tenant, validated legal entity/branch scope, source resource/version(s), stable occurrence key, payload fingerprint, actual effective date, applicable business/financial posting dates, source/obligation/line refs, currency and authorized financial context, evidence refs, reason when exceptional. Each owner effect has deterministic separate step key and authorization. Same occurrence+payload returns previous durable results; differing payload rejected; new legitimate occurrence uses new key even if amount identical. Owners enforce their own source/state/version/cap. Locks acquired in stable order. Return a truthful result with source owner IDs and exact current state: committed, saved evidence only, awaiting owner confirmation, partial with remaining step(s), stale conflict, rejected or correction needed. No generic retry of all steps and no deleting previously committed financial effect to hide a partial outcome.

When multiple owner effects participate in one existing transaction coordinator, confirm the actual enlistment and rollback semantics in tests. Where separate transactions or a real external side effect occur, use owner-defined durable progress and reconciliation via existing outbox/inbox/command-result mechanisms. Do not hold a database transaction open while waiting for an external party or bank. Never claim atomicity from sequential `await` in React. A business action may appear as one primary button while server recovery is multi-step. On a timeout the UI checks original occurrence/owner result before retrying; show unknown/pending distinctly. Do not ask a user to re-enter facts that already committed.

### 4.2 Proposed owner contracts to freeze (not live endpoints)

| Contract intent / responsible provider | Required input / result | Critical guard and recovery | Dependencies |
|---|---|---|---|
| Property Search / sector | scope, filters, page/sort; stable unit/version, safe availability, as-of | not authority to hold; no buyer disclosure; bounded query | RG01,14 |
| Reserve / Extend / Confirm / Release / sector | unit(s), expected versions, party or EOI, expiry policy, evidence, occurrence | single slot under lock, no paid/disputed expiry, replay result | RG01–04 |
| Offer Preview / sector + FinanceBase | property revision, effective price plan, approved override, commercial dates | server totals and price/plan versions, stale preview rejected | RG03 |
| Register Signed Contract / sector | rights/party role(s), terms, evidence, signature/effective date, source occurrence | no fake previous stages, actual dispute evidence distinct from activation | RG04,07 |
| Receive and Apply / Payments + Subledger | actual payer/beneficiary, authorized account/amount/date/method, typed target refs & versions | payment once, owner open-item checks, multi-line max50 current API, durable partial outcome | RG05,08 |
| Attributed Credit Link / approved Payments/Subledger/sector contract | stable receipt/open credit, obligation/component refs, amount, expected versions | owner-backed reservation or approved allocation, no second spendable credit, idempotent transfer upon issue | RG05,07, RE-F1/3 |
| Cheque Capture / Present / Clear / Return / Replace / Payments + Banking | actual instrument event/batch/coverage, bank evidence and owner versions | no cash from paper, one clearance, old/new instrument trace, partial batches | RG06, RE-F2 |
| Legal Billing Source / Invoicing | trusted real-estate source, contract revision + eligible obligation lines, financial policy/date, unique purpose | source provenance + DDL + typed owner guard, same issue once, atomic invoice/GL/AR or correct alternative approved effect | RG07, RE-F1/5 |
| External Settlement / appropriate Finance owners | actual role/recipient, lawful authority, source/effects/amount and links | no ordinary cross-party apply, no fictitious money, bounded approved reversal | RG08, shared G-F1 |
| Amend / Assign / Swap / Cancel / sector + Finance | expected old and target versions, before/after preview, approved authority and financial intent | legal effectiveness condition, no half swap, no unsupported amendment or release | RG04,08 |
| Commission Entitlement / sector + AP/Payroll | attribution and agreement version, eligible source event, beneficiary/amount | trigger once, approval only configured, payout separate and owner controlled | RG09 |
| Project Source Read / Projects | accepted cost/commitment facts, scope/as-of/source versions | no direct schema queries; actualization/correction trace | RG10 |
| Allocation Preview/Commit / sector + approved Accounting | source pool, scope, driver policy and version; per-unit allocations, residual, owner posting result if allowed | pool conservation, missing sources explicit, sold/closed-period adjustment gate | RG10, RE-F4 |
| Forecast Source / Banking & Planning adapters | source occurrences/as-of/expected date/rights coverage and assumptions | duplicate claim suppressed, actual/restricted/forecast separate | RG11 |
| Handover / sector & Support context | unit/contract version, actual date/recipient/evidence/checklist | legal vs physical state separate, case refs scoped, no automatic recognition | RG12 |
| Statement / sector projection | contract/version/as-of/currency and scope, source read outcomes | AR vs commercial due vs actual cash; partial/stale/denied distinct; reconcile and print | RG13 |
| Opening Import / sector + owner openings | source batch/row/hash, cutoff, mappings, actual owner control totals | no historic financial replays, immutable trace, resume/reconcile partial | RG13,14 |

No exact API path or permission string is invented as if implemented. The canonical pack must set route DTOs/status codes/OpenAPI, trusted caller registration, manifest capability names, permission strings and guard conditions, idempotency request header/field convention, source uniqueness/indexes and event versions. Existing owner endpoints with unchanged semantics remain unchanged. Add extension only where the gap matrix requires. For property source invoice extension, current owner source list and SQL constraints both changed through forward migrations and all consumers checked; never bypass owner validation using a direct invoice marker. For collection, prefer adapting existing owner receipt/apply UI and service rather than making a new financial entry form inside Real Estate.

### 4.3 End-to-end command illustrations (planned proof)

1. **Direct already-signed contract:** salesperson/contract role records real parties/unit/document evidence; sector checks right slot and legal authority. If valid, create immutable signed revision and schedule; if conflict, preserve restricted evidence without creating second effective sale. No fabricated quote. Billing intent only when approved financial policy permits. Owner result link not another ledger. Display contract effective separately from invoice, payment and future schedule.
2. **Booking deposit → signed contract:** verified20k received once through Payments, optional EOI without unit. Later atomic hold and signed1200k contract with240k down; link credit once, remaining220k. Only owner application if eligible issued item, otherwise approved credit attribution. No fabricated receipt on conversion. Expired paid/disputed hold follows defined release/refund path.
3. **Actual receipt across two contracts:** authorized customer,100k confirmed receipt. Same-party due A30k/B80k; preview30k/60k,10k unapplied. Owner commits receipt once. If B version changes before apply, receipt survives; return source ID and exact application state. Reload and retry unfinished application only. No false success or new cash, no reselect party. Commercial schedule, AR and owner cash read separately.
4. **Cheque return and replacement:** record actual original custody and intended coverage, not clear cash. Actual presentation, return, replacement links and new instrument custody. If original was financially recognized earlier, owner reversal only of actual effect under signed vector; if not, do not invent negative cash. Match final bank clearance once; project cash forecast excludes duplicate underlying claim.
5. **Swap and refund:** preview old/new rights, actual transferable paid credit, price difference; validate same seller/entity or approved explicit transfer policy. Lock both unit slots in stable order, keep original effective until required legal/financial outcome; target conflict leaves original intact. If partial independently committed finance correction needs resolution, truthful recovery state, no hidden completed swap. Refund balance and actual payout remain separate from commercial unit release.
6. **Cost allocation:** existing owner source invoice/material/expense/commitment events → Projects accepted actual/correction facts → sector allocation run with frozen source and driver basis. Reconcile direct+shared and residual; report projected margin not statutory profit. Only approved Accounting path posts recognition/COGS. New cost later produces correction run; original signed unit price and historic allocation preserved.

## 5. Shared Construction reconciliation — implement once

This is the cross-sector work register, not a command to edit Construction Pack v0.9 now. The final Industry Foundation and both canonical packs must adopt one authoritative owner decision per common seam. Where a Construction requirement is specialized, leave it specialized; do not generalize property contracts and progress certificates into a universal contract. All Construction G-F1–G-F8 remain unresolved per current pack until signed evidence or verified owner implementation says otherwise.

| Construction Research 05 / Pack | Real estate gap | Shared work / distinct responsibility | Freeze owner |
|---|---|---|---|
| G01 project/task/cost dimensions | RG01,10,13 | common Projects context and source fact linkage; distinct site WBS vs property legal hierarchy | Projects + sector owners |
| G02 expense direct path / G03 advances | RG10,14 | one Expenses direct authorized and contextual entry, one custody application recovery; not property deposit as employee advance | Expenses/Payments |
| G04 split site funding | RG05,06 | one actual receipt/allocations and durable completion; project funding attribution vs buyer contractual/AR mapping distinct | Payments/Subledger/Projects |
| G05 direct third-party payment / G-F1 | RG08 | one approved noncash/third-party settlement owner capability, role and accounting vectors; no weakened same-party guard; distinct contract authority | Finance/legal/owner modules |
| G06 materials receipt/issue/custody / G-F5 | RG10 | Inventory owned/non-owned and valuation/cost classification common; no property unit stock workaround | Inventory/Projects |
| G07 purchasing and subcontract commitment | RG10 | same genuine supplier invoice number and PO/service path; Construction specialized subcontract cert only where entitled | Purchasing/Invoicing |
| G08 multi-party contract and certificate billing | RG04,07 | trusted source and idempotency conventions common; Construction's Projects/Purchasing certificate bridge vs distinct property source; no dual path | Projects/Purchasing/Invoicing + sector |
| G09 retention/recovery/fees / G-F2 | RG07–09 | reuse financial contexts and approved deduction/advance/correction owner facts where equivalent; property installment/deposit/maintenance not retention | FinanceBase/Tax/Ledger/Subledger |
| G10 labor/equipment and G-F6 | RG10 | actual payroll/equipment facts once, no sector ledger; not required for outsource-only developer | Projects/HR/Payroll/FixedAssets |
| G11 statements/close | RG13 | source-bound projections, distinct cost/cash/commitment, actual closure; property long-lived sale and delivery separate from project execution close | Projects/Accounting/sector |
| G12 recovery, lifecycle, import | RG13–14 | one entitlement, owner result/retry, migration reconciliation and guarded routes; no duplicate orchestration framework | Platform/owners |
| G-F3 country tax / G-F4 revenue,WIP,agency | RG07,10–11 | common finance semantic fact framework and official country version; distinct certificate vs unit sale tax/recognition vectors | Tax/Accounting/legal |
| G-F7 exact foundation / G-F8 pilot | RG14 and §11 | one minimal composition contract, both verticals keep their distinct use cases, actual product acceptance | Product/architecture/QA |

Additional new shared candidate from RE03/05: physical cheque custody, incoming/outgoing presentation/return/replacement and bank evidence. Construction supplier and owner cheque payments must reuse the same owner capability if within its approved scope. Do not force cheque implementation into Construction scope retroactively without reconciling its canonical requirements. Likewise restricted receivable assignment is real-estate-driven; only share generic recipient/authority/treasury boundaries proved useful. No automatic new Foundation module. Implement generic owner correction once and add regression from each relevant vertical. If current owner code changes between mission baselines, refresh source evidence and migration plan; do not apply stale patch twice.

## 6. Frontend reuse and actual targeted correction register

| Item / current evidence | Decision | Required verification, not implied by existence |
|---|---|---|
| CRM task routes L34–84 | C: contextual link to sector offer/reservation; CRM still own customer funnel | narrow sales role, no coarse module gate; return to original filters |
| Projects workspace L123,238–251 | C: existing execution/cost details link into unit/project scope | no unrelated module task tabs inside record; authorized cost visibility |
| `receive-payment-dialog.tsx` L49,116–129 | E: inherited known contract party/account context, local date, stable owner completion and recovery; ordinary receipt stays simple | actual browser near midnight, response lost after create or complete, no second receipt |
| `apply-payment-dialog.tsx` L32,99–110 | E: multi-target grid/suggestion with owner open-item versions and caps, commercial vs legal target separation | one100k receipt, two lines, residual, stale row and API readback; existing one-target still works |
| Banking existing reconciliation/forecast surfaces | C/E: instrument and restricted/assigned-right result; exact existing UI contract still U | inspect actual pages before modifying, no duplicate banking workspace |
| Support case and source reference DTO | C/E: existing case creation with authorized property context | source allowlist and prior buyer scope actual validation, no duplicate case |
| ComboBox L58,566–581 | R: smart lookup + authorized Quick Create for actual master data | keyboard/search, one option read-only, no free-text entity IDs; preserve entered text on return |
| `use-fast-grid-navigation.ts` L11–13,37–86 | R/C: bounded plan/cheque/migration grid using actual hook | Enter/arrow/numpad/paste and no accidental posting; real per-row validation |
| `draft-storage.ts` L23–87 | R/C: recover unsent draft within valid policy; not financial state | clear scope/session, no sensitive file or identity persistence, no committed duplicate |
| Shared page archetypes, fields, forms, visual tokens, i18n | R (RE04 source/profile evidence, not all implementations reopened) | actual imports/props, full six states, RTL/LTR and responsive screenshots |
| Shared destination registry, PermissionGuard, command palette | R/E: register only real independent tasks, narrow guards and same discoverability | direct URL, favorites/recents, branch/entity switch, ReadOnly/WindDown; API authoritative |
| My Work / notifications architecture | C/E only if real owner adapter verified | bounded owner task source, no universal task table, read notification not completion |

**Interaction contract:** preserve RE04 GOV01–11. ListPage is browse/search/filter only; row inspector where appropriate, preserve scroll/page/query; genuinely complex document has guarded deep link; quick 1–4 meaningful fields use focused Dialog, medium 5–12 choose governed modal or dedicated route, complex multi-line/13+ dedicated creation page, no create form mixed with register. Record tabs only within one record/workbench, independent tasks canonical routes. Existing Oxford Navy #102a43 header, #f0f4f8 canvas, white cards and governed borders/tokens, no new theme/UI framework. Use actual Design System and responsive primitives rather than replicating mockups. Inherit trusted context, no tenant input, hide singleton selectors; use shared Money/Quantity/LocalDate formatting from backend currency and precision, unknown shown distinctly not zero. Arabic market terms e.g. جدية الحجز، الأقساط المستحقة، المحصل فعليًا، شيك تحت التحصيل، تنازل، استبدال، تسليم; semantic parity, no raw enums/UUIDs. One primary action with explicit consequence. Six UI states (loading, empty, error, no permission, partial, stale) plus independent business/lifecycle states. No false pending, success, approval, empty or cash status. Explain missing capability and next owner step. Mobile web and keyboard desktop; no persistent offline posting in current scope. Preserve RE04 timing targets as hypotheses only. Bulk paste/import and daily entry supported without spreadsheet as operational dependency.

## 7. Task-to-code disposition — complete RE04 subjourney set

| Task | Disposition | Target owner route/form and minimum seam | Gap IDs |
|---|---|---|---|
| RE-UX01 | N/C | sector setup/migration form, public Projects link, hierarchy+release | RG01,13,14 |
| RE-UX02 | N | sector ListPage, optional alternate floor board, safe inspector and search | RG01,14 |
| RE-UX03 | N/R/E | sector offer DocumentPage with FinanceBase preview, no stock order | RG03,14 |
| RE-UX04a | N/C/E/G | EOI focused dialog, CRM source and existing owner unallocated receipt | RG02,05,08 |
| RE-UX04b | N/G | hold dialog and exclusive slot command, existing credit linked | RG01,02,04,05 |
| RE-UX05 | N/E/G | direct signed contract document, typed owner source billing, buyer roles | RG01,03,04,07,08 |
| RE-UX06 | C/E/G | existing Payments receive/apply context and multiple targets | RG05,07,08,14 |
| RE-UX07a | E/G | Payments instrument batch dedicated grid, obligation coverage | RG06,05,14 |
| RE-UX07b | E/R/G | Payments/Banking actual instrument state, reconciliation and return actions | RG06,05,08 |
| RE-UX08 | N/C/E | collections list/read projection, existing owner action | RG05,06,13 |
| RE-UX09a | N/E/G | sector schedule amendment document, owner links and correction | RG03,04,05,07 |
| RE-UX09b | N/E/G | preview early concession and settlement via same owners | RG03,04,05,07,08 |
| RE-UX10 | N/E/G | sector cancel preview and legal release, actual owner refund | RG01,04,07,08 |
| RE-UX11a | N/E/G | buyer assignment evidence and approved owner transfer | RG04,05,08,12 |
| RE-UX11b | N/E/G | swap locked old/new unit, owner credit carry | RG01,04,05,08 |
| RE-UX12 | N/C/E/G | attribution/commission eligibility, existing AP/payroll/Payments action | RG02,09,08 |
| RE-UX13a | R/C/E | Projects/Purchasing/Expenses/Inventory actual owner form; optional Construction | RG10,14 |
| RE-UX13b | N/E/G | sector allocation DocumentPage, approved Accounting effects | RG10,07 |
| RE-UX13c | C/E/G | Banking/Planning forecast, typed assigned-right evidence | RG11,08 |
| RE-UX14 | N/G | sector handover doc and owner readiness/clearance | RG04,12,07 |
| RE-UX15 | R/C/E | Support/Service existing case with scoped context | RG12,14 |
| RE-UX16 | N/C/E | sector contract statement read projection, owner drillthrough/print | RG05,06,07,08,09,13 |
| RE-UX17 | N/E/G | staged migration wizard, actual owner opening capability and reconcile | RG01,04,06,13,14 |
| RE-UX18 | N/C/E | compact portfolio/owner projections, actionable drill-through | RG10,11,13,14 |

These 24 rows retain the RE04 identifiers and not 24 new routes. The 7 grouped task concepts from RE04 remain IA proposal. Exact independent destinations, route mode and permission expressions must be mapped to manifest-owned permission strings before coding; no speculative `realestate.*` permission advertised as existing. Use the existing module root landing resolver. A narrow collector need not possess property management or project cost access; source context fields are minimal authorized summaries, not full owner permission bypass. A salesperson without cost permission cannot read margin through portfolio or API export. Record-specific data access must not be inferred from successful menu visibility.

## 8. Proposed implementation work sequence after canonical freeze

Work packages are internal sequencing for one authorized mission; no user approval request per slice. Do not begin coding on this research alone. Before each combined owner extension, update its canonical owner pack/contract per repository governance and reconcile Construction shared work once. Independent work can proceed within a later authorized scope even if a dependent legal/financial effect is gated; do not report complete while an essential documented capability remains unresolved. Check current SHA, avoid regressions and scope creep; no broad existing-system cleanup.

| Work package | Scope and dependency | Minimum exit evidence (planned) |
|---|---|---|
| W0 Design freeze | close exact RE-G/RE-F and common G-F decisions, pilot scope/entitlement matrix, source contracts, canonical owner amendments, signed vectors | approved canonical Design Packs, foundation decision and executable acceptance ledger; no implementation authorization inferred |
| W1 Minimal composition & scoped identity | RG14, RG01; platform registry/activation preview and unit schema/right invariant | actual module entitlement & narrow scope, PostgreSQL concurrent reservation tests, no change to existing tenants |
| W2 Property commercial core | RG02–04; direct signed evidence, offer/plan and versioned right | real sales/contract browser flow and competing sessions, legal gating, source snapshots and actual seed |
| W3 Shared collections and instrument owner extension | RG05–06, RG08; consolidate Construction shared payment and custody settlements where authorized | one cash/GL/AR result, multi-line recovery, instrument and reconciliation vectors, no cross-party ordinary apply regression |
| W4 Approved property financial source and lifecycle | RG07, RG04, RG08; actual issuance/correction/assignment/swap/refund | source API/SQL/permission parity, full owner transactions and replay, before/after legal right state |
| W5 Commission and development costs | RG09–10, shared owner source improvements, approved classification | entitlement/settlement/expense/cost reconciliation, optional Construction disabled, versioned allocation and correction |
| W6 Forecast, handover and Support | RG11–12; approved assigned rights/cash restriction, actual cases | no duplicate forecast, actual handover future installments, old buyer denied, owner case proof |
| W7 Statements, opening migration and operational completion | RG13, remaining RG14; role-specific drilldown, actual opening proof and bulk | source totals, partial/unknown states, import replay, permission and usability evidence |
| W8 Final integrated acceptance | all gaps and predecessor IDs, full project gates after final relevant change | real API/PostgreSQL/browser, both languages, actual screenshots inspected, evidence ledger, final SHA/CI/status per repository; human product acceptance separate |

No stage is a reason to publish an incomplete vertical as complete. Existing modules retain their own documented release gates. If the actual source has a functioning seam at execution, reuse rather than rewrite. If missing backend function blocks authorized combined journey, implement in owner path, not frontend fabricated result. For frontend-only authority, record exact missing owner contract and complete independent scope, no backend change without authorization. The future Agent must resolve in-scope defects and verify after last relevant change; never just return a status report of solvable defects. Maintain existing durable mission checkpoint with completed/remaining IDs and exact evidence; no new generic tracking system. Follow current root/scoped command and stopping rules, no fabricated PASS.

## 9. Acceptance and verification map

All IDs and source fixtures retained. See generated Appendix A for full predecessor and UX crosswalk to RG groups. Appendix B below preserves exact predecessor expected results from the original acceptance tables so the implementation Agent cannot replace a finance fixture with a screenshot-only test. Mapping is trace coverage, not functional coverage or executed tests. Use real PostgreSQL, authorized test tenant/legal entity/branches, canonical Development Seed, disposable mutating acceptance scope. Where needed add signed accountant/legal vectors and exact owner journal/open-item/control assertions. Do not reduce cases to a happy path. Human pilot timing/field evidence is independent of automation.

**Required cross-cutting regression:** (i) actual two-session concurrency for hold/confirm/expiry/swap and allocations; (ii) response loss after owner commit, recover stable identity and exact result, replay same payload, reject changed payload; (iii) same actual event not duplicated through alternate entry/source, source spoof blocked; (iv) approved posting/correction/period/FX/tax and owner controls, no weakening current settlement guard; (v) scoped access denial in API/direct route and no data leak after scope changes; (vi) source partial/stale not zero and print totals match authorized report; (vii) outsourced development without Construction; (viii) direct routine authorized action, real configured exception, no artificial approval; (ix) existing core owner journeys pass after extension; (x) final real-stack visual inspection in RTL and LTR desktop/mobile and keyboard.

## 10. Mandatory Agent contract — current project governance

Before repository change, reopen exact current `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`, applicable canonical module packs and `.agents/skills/erp-backend-architect/SKILL.md`, `.agents/skills/erp-frontend-architect/SKILL.md`, `.erp-frontend/profile.md`, their relevant references and Analysis skill if applicable. Record baseline SHA, actual files read, canonical scope and dependency decision. No reliance on this research as a substitute. Resolve conflicts rather than silently prefer a working existing pattern. Documentation-only research does not need runtime gate; future implementation does. Combined mission must follow both area rules; do not use frontend-only diff isolation to reject authorized owner fixes. Root manual controls completion. Use actual current prescribed build/architecture/security/migration/OpenAPI/localization/seed/test/real-stack/release gates, not outdated guessed commands. Focused tests during development; full required gates after final relevant change. Record command/result/count and final source SHA; inspect every final screenshot personally. No `MODULE COMPLETE`, `BACKEND COMPLETE` or `FRONTEND COMPLETE` with unmet required gate, unresolved documented behavior or unverified runtime.

**Coverage ledger:** each requirement R01–10 and RE-UX/task acceptance scenario → business invariant → owner table/constraint and migration → owner API + authorization → seed → UI + i18n → automated positive and negative proof → actual runtime/owner readback and browser visual evidence → PASS/FAIL/NOT RUN. Each owner extension also traces its pre-existing owner regression and shared Construction counterpart. Mark not-applicable only with precise reason. Each critical gap record source locator and test; no speculative new infrastructure.

**Pre-Code Card (mandatory for each user journey; example RG05 / RE-UX06):** user collector; actual task receive once and allocate; inherited active entity, authorized contract/customer and defaults from owner, meaningful choices actual amount/method/account only if not uniquely resolved, actual local business date default with valid override, actual payer if different and evidence when needed. Derived owner available credit, commercial due and issued AR, eligible allocation lines, residual and status. Removed tenant/company selector (single authorized), internal UUIDs, duplicate customer/contract/unit entry, accounting fact type selector, fake approval. Conditional third party/FX/cheque/legal effect uses approved owner path. Primary action `تسجيل الدفعة` (or explicit consequence for allocation when actual), result `تم تسجيل الدفعة — المتبقي غير موزع` if owner receipt valid but application incomplete, not `تم السداد` without proof. Actual receipt/AR/credit authoritative from Payments/Subledger; sector commercial mapping, scoped versions and result links; no browser saga. Correction via owner application reversal (actual cash unchanged) or actual payment reversal with approved reason; posted immutable. Six UI states and lifecycle distinctions; source unavailable not zero. Query scope keyed by authorized legal entity/party/contract as materially relevant; invalidate actual receipt, available credit, owner AR and statement on confirmed effect; pending response checks occurrence result; revalidate versions on submit, preserve valid unsent input, clear protected cache/drafts on scope/session change. Component reuse actual owner dialog, MoneyField/PartyPicker and shared grid only after inspecting actual exports. Verify F01/F03/F04 separately, F07/08 wrong allocation and lost response, same-party guard and two-browser contention, real owner journal/open-item counts, Arabic RTL/LTR responsive, keyboard, timing target unmeasured. This example is proposed specification not approved exact API/field list; canonical freeze must close owner seam before coding.

**Seven blocking Product/UX gates (RE04 §12 and current Skill L196–202):**

| Gate | Required evidence |
|---|---|
| Product Simplicity | real routine direct action, no forced fake prior document or needless approval, clear primary action and recoverable exception |
| Context Inheritance | known company/branch/customer/project/unit not reselected; actual narrow scope and safe switch |
| Field Necessity | reviewed I/R/D/C/X field inventory with business reason, validation, owner, override and lifecycle |
| Workflow Efficiency | same task from record/worklist/search reaches same owner; no re-entry, no mixed list/form, bounded bulk/keyboard and supported no-Excel path |
| Market Language | actual Arabic terms and plain business errors/status, no implementation codes |
| Localization Semantics | i18n resource parity, Arabic RTL/English LTR, bidirectional currency/ID formatting and accessibility; inspect actual render |
| Real Product/UX Acceptance | real frontend/API/PostgreSQL Development Seed and actual owner results, screenshot inspection after last change, narrow-role and negative evidence; pilot separate |

A green build cannot waive these. Review current quality-gates references, including source/cache freshness and actual permissions. No browser Redis, no arbitrary polling copied from unrelated modules, use owner freshness contract. If live backend is missing documented capability, queue owning fix under authorized combined mission rather than invent frontend values. Real user timing targets from RE04 remain goals, not guarantees. No claim Research 05 verified human ease of use.

## 11. Decision register and freeze blockers

This study settles *proposed architecture direction* but cannot sign country-specific legal/accounting treatment. Existing research gates retained with owner and exact closure evidence. No blanket stop for independent design; no implementing financial shortcut as default. Close exact technical interfaces at canonical pack/foundation freeze, not during coding. Field and financial samples needed are listed for the reviewer, not a demand to the Product Owner to personally resolve every technical detail.

| Gate | Current disposition and closure evidence | Blocked effect |
|---|---|---|
| RE-G01 / RE-F5 legal seller, release/title | open: actual legal seller/land authority, launch jurisdiction, redacted release/reservation/signed documents, local counsel and current country requirements | legal activation/release/registration; setup/evidence may remain independent |
| RE-G02 / RE-F3 amendments and cancellation | open: actual legal terms, assignment/swap/fee/refund/notice, co-buyer and succession, release timing and authorized recipient; counsel/finance | effective rights change and settlement, no default fee |
| RE-G03 / RE-F1 financial claim & recognition | open: signed contract type and accounting framework, unconditional AR timing, advance/contract asset/liability, invoice/tax/recognition/cost-of-sale, golden journals/open items; approve explicit source | statutory posting, no fake AR or revenue |
| RE-F2 instruments | partial source discovery, policy and exact DDL/API missing: Payments/Banking/Subledger/Ledger approved custody/clearance/bounce/replacement/outgoing and remittance vectors, privacy, batch | complete cheque instrument effect; valid routine payment independent |
| RE-F3 cross-party/custody | same-party guard confirmed; noncash/recipient/transferable credit/refund effect unresolved shared G-F1; approved semantic fact/transaction/reversal/FX and owner cap | actual third-party transfer/remittance, unsupported refund or credit reservation |
| RE-G04 / RE-F4 cost and commission | open: project sources and allocation proposal; approved eligible pools/driver/denominator, sold-unit corrections, borrowing cost, broker/employee trigger and AP/Payroll capability; current owner contract verification | production unit-cost/commission posting and correct statutory classification |
| RE-G05 broker eligibility | open: actual agreement, authorized attribution, disputes/split and legal earning/recovery, exact owner AP/payroll | commission payout/entitlement where unsupported; referral capture independent |
| RE-G08 / RE-F5 restricted/financing/tax | open: actual restricted account, collection rights, recipient/remittance, escrow and applicable tax/e-doc, local law and finance treatment, approved launch-country pack | affected pilot and unsupported finance; advanced securities automation deferred unless necessary |
| RE-G06 / RE-F6 exact architecture | source gap study complete for selected surfaces, NOT full DDL/API/runtime audit. Freeze actual current owner manifest capabilities, permission strings/route modes and DTOs, source consumers/OpenAPI, constraint migrations, event graph, idempotency result/retry, exact owner DDL, activation DAG and canonical pack updates. Explicit shared Construction reconciliation G-F1–7 | coding authorization and affected extensions; no invented API/runtime claims |
| RE-G07 / RE-F7 / G-F8 pilot | open: actual developer source files and staff walkthrough, signed policy and measured task pilot; real-stack proof and Product Owner acceptance after implementation | usability superiority, market completeness and release |

Decisions made here without explicit user instruction on the technical choice: explicit trusted real-estate invoice source rather than Projects bridge (subject to signed accounting rule); one sector offer model rather than mirrored generic quote; sector unit-right-slot model rather than stock reservation; Payments as proposed cheque custody owner; retain list-first UI and optional accessible floor board from RE04; keep advanced financing engine, mortgage origination, rental/property-management/community billing, full offline posting, external portals/automatic regulator integration outside present proposed scope unless pilot requires. Each is a reasoned design candidate for canonical freeze, not an implemented fact. Independent property source and common owner improvements protect native TODIR and avoid two issuance paths. No arbitrary new module number or registry entry. If legal/accounting review requires different owner semantic path, reconcile once in canonical docs and keep one authority.

## 12. Existing test evidence inventory — definitions only

Tests below were inspected by source declaration/selected excerpts at current pin; no tests run. Reuse useful fixtures or add new tests with real owner outcomes; file names do not prove coverage of property rights, current runtime or previously claimed results.

| Actual repository test | Source locator / stated scenario | New property-specific proof needed |
|---|---|---|
| `backend/Tests/Integration/CrmPostgresIntegrationTests.cs` | L29 lifecycle/idempotency; L135 external event/inbox; L444 conversion/CRM-to-Sales handoff | unit-interest adapter, EOI and competing attribution/direct contract |
| `backend/Tests/Integration/SalesPostgresIntegrationTests.cs` | L10 seed and forced RLS | no fake stock reservation or generic property fulfillment; old Sales regression |
| `backend/Tests/Integration/PaymentsPostgresIntegrationTests.cs` | L209 unknown bank receipt once; L394 concurrent completion; L898 expense reconciliation; L1051 refund eligibility | contextual receipt across contracts, recovery, cheque instrument, approved recipient/refund, unchanged shared expense flows |
| `backend/Tests/Modules/Subledger/SubledgerPostgresIntegrationTests.cs` | L52 exposure, L173 historical aging, L236 credits, L360 stale suggestion, L381/430/466 FX, L613 control reconciliation, L649 openings, L733 multi-party control totals | legal obligation mapping, multi-line and owner credit reservation, no cross-party ordinary application, precise correction and as-of |
| `backend/Tests/Modules/Banking/BankingPostgresIntegrationTests.cs` | L45 opening reconciliation, L142 feed replay, L220 many-line match, L299 reject client balance | cheque custody and clearance/return/replacement, assigned rights and forecast dedupe |
| `backend/Tests/Integration/ProjectsCrossModuleAcceptanceTests.cs` | L134 expense, L453 issue reversal, L688 invoice, L732 settlement reversal, L844 actualization, L1011 budget totals, L1100 competing approval, L1257 canonical source reconciliation | property allocation source conservation, outsource with Construction disabled, corrections and sold-unit basis |
| `backend/Tests/Integration/SupportAccessIntegrationTests.cs` | file opened, no specific assertion claimed from excerpt | property reference and former buyer portal/case/attachment revocation |
| `frontend/tests/e2e/payments-flow.spec.ts` | L703 receipt without invoice, L743 application, L767 advances, L819 refund, L844 reversal, L919 permissions, L931 status separation | actual stack verify fixture/mocking mode at execution; one multi-contract journey and lost-response recovery, local date and true instrument state |
| `frontend/tests/e2e/projects-real-stack.spec.ts` | L71 real auth/seed, L119 summary, L207 billing, L266 negative auth | actual unit cost/forecast and scope with existing owner path |
| `frontend/tests/e2e/support-real-stack.spec.ts` | L136 restricted agent, L187 handoff, L556 bounded navigation, L589 portal, L691 RTL/LTR | real context link and prior-buyer denial |

Repository tree also contains Planning, Invoicing, Subledger, Banking, Sales and CRM e2e and integration tests; those not listed as opened are candidate inventory only. At execution read actual assertions and run relevant tests. New unit-right concurrency, sector lifecycle, source whitelist and forward migration, property owner allocation and browser journeys must be added, not merely asserted by adjacent tests. Database bootstrap and actual upgraded environment both verified; no destructive migration or direct owner schema data insertion. Tests check real accepted business result, not only HTTP 200 or screenshot. Regression includes existing owner operations unaffected by property source extension.

## 13. Pinned repository source register

All links below are relative to the exact commit above, not floating `dev`. Line ranges point to verified excerpts or definitions. File bodies not exhaustively audited; no unsupported database runtime assertion. Use `[repo at pin](https://github.com/ahmedAbdelal96/todir-erp/tree/c774051b2234ca4f6afdaa205c484c1222f011e3)` and the paths below for exact source. Governance files §1 were reopened; other source references inherited only as marked. No new market/legal browsing was necessary for this private source gap analysis; predecessor public sources remain supporting research, not independent verification here.

| Pinned source | Evidence location |
|---|---|
| [`backend/Modules/Sales/DTOs/SalesContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Sales/DTOs/SalesContracts.cs#L3) | L3–15,25–32: quote/order/quantity/party |
| [`backend/Modules/Sales/Services/SalesService.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Sales/Services/SalesService.cs#L82) | L82–108,132,166,296–312: source conversion and stock reservation |
| [`backend/Modules/CRM/DTOs/CrmContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/CRM/DTOs/CrmContracts.cs#L4) | L4–17,28–31: lead/opportunity/interest |
| [`backend/Modules/CRM/Services/CrmService.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/CRM/Services/CrmService.cs#L57) | L57–72,117–125: conversion and quote handoff |
| [`backend/Modules/Support/DTOs/SupportContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Support/DTOs/SupportContracts.cs#L5) | L5,14–34: case metadata/source reference |
| [`backend/Modules/Payments/Services/PaymentsService.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Payments/Services/PaymentsService.cs#L432) | L432,442–492: cheque read, complete and apply |
| [`backend/Modules/Payments/Repositories/PaymentsRepository.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Payments/Repositories/PaymentsRepository.cs#L1371) | L1371–1389: cheque in transit |
| [`backend/Modules/Subledger/Repositories/SubledgerRepository.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Subledger/Repositories/SubledgerRepository.cs#L1320) | L1320–1337: pair invariants |
| [`backend/Modules/Banking/Services/BankingService.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Banking/Services/BankingService.cs#L61) | L61–90,132–135: reconcile, forecast, cheque |
| [`backend/Modules/Invoicing/Services/InvoiceSourceRequestMapper.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Invoicing/Services/InvoiceSourceRequestMapper.cs#L18) | L18–43: whitelist, direction, provenance |
| [`backend/Modules/Invoicing/Services/InvoiceAccountingFactTypeResolver.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Invoicing/Services/InvoiceAccountingFactTypeResolver.cs#L8) | L8–16: fact type |
| [`backend/Modules/Invoicing/Services/InvoicingService.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Invoicing/Services/InvoicingService.cs#L305) | L305–380: finalization and transactional effects |
| [`backend/Modules/Projects/Repositories/ProjectsRepository.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Modules/Projects/Repositories/ProjectsRepository.cs#L297) | L297–341: source facts and commitment actualization |
| [`backend/Shared/Contracts/ProjectsContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Shared/Contracts/ProjectsContracts.cs#L13) | L13–40: source integration |
| [`backend/Shared/Contracts/SupportOwnerHandoffContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Shared/Contracts/SupportOwnerHandoffContracts.cs#L5) | L5–38: typed handoffs |
| [`backend/Shared/Contracts/SubledgerContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Shared/Contracts/SubledgerContracts.cs#L34) | L34–97,122–124,191–201: financial schedule, application, statement |
| [`backend/Shared/Contracts/FinanceBaseContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Shared/Contracts/FinanceBaseContracts.cs#L90) | L90–124: financial context and schedule |
| [`backend/Shared/Contracts/PlatformContracts.cs`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/Shared/Contracts/PlatformContracts.cs#L21) | L21–38: verified files and approvals |
| [`backend/DbMigrator/Database/bootstrap/projects-schema.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/projects-schema.sql#L5) | L5–16,42–57: project and work nodes |
| [`backend/DbMigrator/Database/bootstrap/sales-schema.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/sales-schema.sql#L26) | L26–55: quote and revisions |
| [`backend/DbMigrator/Database/bootstrap/crm-forward-fix-conversion-uniqueness.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/crm-forward-fix-conversion-uniqueness.sql#L2) | L2: conversion uniqueness |
| [`backend/DbMigrator/Database/bootstrap/payments-schema.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/payments-schema.sql#L59) | L59,65–96: payment method and record |
| [`backend/DbMigrator/Database/bootstrap/subledger-schema.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/subledger-schema.sql#L37) | L37–125: open items and application key |
| [`backend/DbMigrator/Database/bootstrap/banking-forward-fix-settlement-lifecycle.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/banking-forward-fix-settlement-lifecycle.sql#L14) | L14,19: statement reference/index |
| [`backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-service-source.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-service-source.sql#L9) | L9–11: earlier whitelist |
| [`backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-z-direct-source.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-z-direct-source.sql#L9) | L9–12: later direct-source whitelist |
| [`backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-zz-owner-source-contract.sql`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/backend/DbMigrator/Database/bootstrap/invoicing-forward-fix-zz-owner-source-contract.sql#L1) | L1–31: provenance and RLS change marker |
| [`frontend/modules/payments/features/receive-payment-dialog.tsx`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/modules/payments/features/receive-payment-dialog.tsx#L49) | L49,116–129: date and create/complete |
| [`frontend/modules/payments/features/apply-payment-dialog.tsx`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/modules/payments/features/apply-payment-dialog.tsx#L32) | L32,99–110: single application target |
| [`frontend/modules/crm/routes.tsx`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/modules/crm/routes.tsx#L34) | L34–84: guarded task routes |
| [`frontend/modules/projects/pages/project-workspace-page.tsx`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/modules/projects/pages/project-workspace-page.tsx#L123) | L123,238–251: contextual tabs |
| [`frontend/components/primitives/combobox.tsx`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/components/primitives/combobox.tsx#L58) | L58,566–581: authorized quick-create surface |
| [`frontend/components/grid/use-fast-grid-navigation.ts`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/components/grid/use-fast-grid-navigation.ts#L11) | L11–13,37–86: grid navigation |
| [`frontend/components/forms/draft-storage.ts`](https://github.com/ahmedAbdelal96/todir-erp/blob/c774051b2234ca4f6afdaa205c484c1222f011e3/frontend/components/forms/draft-storage.ts#L23) | L23–87: session draft storage |

Test files and locators are in §12. All paths listed there and governance files in §1 use the same commit base. A complete tree listing, not a running database or application, was used to establish registered module directory inventory.

## Appendix A. Full acceptance trace to gaps

RE04 crosswalk preserved verbatim for predecessor mapping; the RG mapping is the new source-gap responsibility. All proof is planned, NOT RUN. Cross-cutting RE4-U32–38 apply additionally to each applicable earlier scenario; similar scenarios do not substitute for distinct expected values.

| Predecessor ID | RE04 proof | Owning gaps | Status |
|---|---|---|---|
| RE-A01 | RE4-U01 | RG01, RG13, RG14 | NOT RUN |
| RE-A02 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE-A03 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE-A04 | RE4-U04 | RG03, RG14 | NOT RUN |
| RE-A05 | RE4-U04 | RG03, RG14 | NOT RUN |
| RE-A06 | RE4-U06 | RG02, RG03, RG04, RG05, RG07 | NOT RUN |
| RE-A07 | RE4-U07 | RG01, RG04, RG07 | NOT RUN |
| RE-A08 | RE4-U08 | RG01, RG04, RG08 | NOT RUN |
| RE-A09 | RE4-U09 | RG05, RG07, RG13 | NOT RUN |
| RE-A10 | RE4-U10 | RG05, RG07, RG13 | NOT RUN |
| RE-A11 | RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE-A12 | RE4-U11 | RG05, RG14 | NOT RUN |
| RE-A13 | RE4-U17 | RG03, RG04, RG05, RG07 | NOT RUN |
| RE-A14 | RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE-A15 | RE4-U20 | RG04, RG05, RG08, RG12 | NOT RUN |
| RE-A16 | RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE-A17 | RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE-A18 | RE4-U23 | RG10, RG14 | NOT RUN |
| RE-A19 | RE4-U24 | RG10, RG07 | NOT RUN |
| RE-A20 | RE4-U27 | RG04, RG07, RG12 | NOT RUN |
| RE-A21 | RE4-U27 | RG04, RG07, RG12 | NOT RUN |
| RE-A22 | RE4-U30 | RG01, RG04, RG06, RG13, RG14 | NOT RUN |
| RE-A23 | RE4-U31 | RG10, RG11, RG13, RG14 | NOT RUN |
| RE-A24 | RE4-U34 | RG14, RG01, RG12 | NOT RUN |
| RE-A25 | RE4-U33 | RG14 | NOT RUN |
| RE-A26 | RE4-U36 | RG14 | NOT RUN |
| RE-A27 | RE4-U37 | RG05, RG06, RG07, RG08, RG09, RG10, RG11, RG14 | NOT RUN |
| RE-A28 | RE4-U34 | RG14, RG01, RG12 | NOT RUN |
| RE2-A01 | RE4-U01 | RG01, RG13, RG14 | NOT RUN |
| RE2-A02 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE2-A03 | RE4-U01 | RG01, RG13, RG14 | NOT RUN |
| RE2-A04 | RE4-U01 | RG01, RG13, RG14 | NOT RUN |
| RE2-A05 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE2-A06 | RE4-U04 | RG03, RG14 | NOT RUN |
| RE2-A07 | RE4-U04 | RG03, RG14 | NOT RUN |
| RE2-A08 | RE4-U04 | RG03, RG14 | NOT RUN |
| RE2-A09 | RE4-U06 | RG02, RG03, RG04, RG05, RG07 | NOT RUN |
| RE2-A10 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE2-A11 | RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE2-A12 | RE4-U05 | RG02, RG05, RG08 | NOT RUN |
| RE2-A13 | RE4-U07 | RG01, RG04, RG07 | NOT RUN |
| RE2-A14 | RE4-U08 | RG01, RG04, RG08 | NOT RUN |
| RE2-A15 | RE4-U08 | RG01, RG04, RG08 | NOT RUN |
| RE2-A16 | RE4-U10 | RG05, RG07, RG13 | NOT RUN |
| RE2-A17 | RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE2-A18 | RE4-U17 | RG03, RG04, RG05, RG07 | NOT RUN |
| RE2-A19 | RE4-U17 | RG03, RG04, RG05, RG07 | NOT RUN |
| RE2-A20 | RE4-U18 | RG03, RG04, RG05, RG07, RG08 | NOT RUN |
| RE2-A21 | RE4-U20 | RG04, RG05, RG08, RG12 | NOT RUN |
| RE2-A22 | RE4-U21 | RG01, RG04, RG05, RG08 | NOT RUN |
| RE2-A23 | RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE2-A24 | RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE2-A25 | RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE2-A26 | RE4-U27 | RG04, RG07, RG12 | NOT RUN |
| RE2-A27 | RE4-U30 | RG01, RG04, RG06, RG13, RG14 | NOT RUN |
| RE2-A28 | RE4-U31 | RG10, RG11, RG13, RG14 | NOT RUN |
| RE2-A29 | RE4-U34 | RG14, RG01, RG12 | NOT RUN |
| RE2-A30 | RE4-U36 | RG14 | NOT RUN |
| RE2-A31 | RE4-U11 | RG05, RG14 | NOT RUN |
| RE2-A32 | RE4-U23 | RG10, RG14 | NOT RUN |
| RE3-A01 | RE4-U06 | RG02, RG03, RG04, RG05, RG07 | NOT RUN |
| RE3-A02 | RE4-U09 | RG05, RG07, RG13 | NOT RUN |
| RE3-A03 | RE4-U29 | RG05, RG06, RG07, RG08, RG09, RG13 | NOT RUN |
| RE3-A04 | RE4-U10 | RG05, RG07, RG13 | NOT RUN |
| RE3-A05 | RE4-U10 | RG05, RG07, RG13 | NOT RUN |
| RE3-A06 | RE4-U05 | RG02, RG05, RG08 | NOT RUN |
| RE3-A07 | RE4-U12 | RG05, RG06, RG08 | NOT RUN |
| RE3-A08 | RE4-U11 | RG05, RG14 | NOT RUN |
| RE3-A09 | RE4-U11 | RG05, RG14 | NOT RUN |
| RE3-A10 | RE4-U12 | RG05, RG06, RG08 | NOT RUN |
| RE3-A11 | RE4-U05 | RG02, RG05, RG08 | NOT RUN |
| RE3-A12 | RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE3-A13 | RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE3-A14 | RE4-U15 | RG06, RG11 | NOT RUN |
| RE3-A15 | RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE3-A16 | RE4-U17 | RG03, RG04, RG05, RG07 | NOT RUN |
| RE3-A17 | RE4-U18 | RG03, RG04, RG05, RG07, RG08 | NOT RUN |
| RE3-A18 | RE4-U20 | RG04, RG05, RG08, RG12 | NOT RUN |
| RE3-A19 | RE4-U21 | RG01, RG04, RG05, RG08 | NOT RUN |
| RE3-A20 | RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE3-A21 | RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE3-A22 | RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE3-A23 | RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE3-A24 | RE4-U29 | RG05, RG06, RG07, RG08, RG09, RG13 | NOT RUN |
| RE3-A25 | RE4-U23 | RG10, RG14 | NOT RUN |
| RE3-A26 | RE4-U24 | RG10, RG07 | NOT RUN |
| RE3-A27 | RE4-U24 | RG10, RG07 | NOT RUN |
| RE3-A28 | RE4-U25 | RG10, RG07, RG11 | NOT RUN |
| RE3-A29 | RE4-U24 | RG10, RG07 | NOT RUN |
| RE3-A30 | RE4-U25 | RG10, RG07, RG11 | NOT RUN |
| RE3-A31 | RE4-U26 | RG11, RG08 | NOT RUN |
| RE3-A32 | RE4-U26 | RG11, RG08 | NOT RUN |
| RE3-A33 | RE4-U27 | RG04, RG07, RG12 | NOT RUN |
| RE3-A34 | RE4-U30 | RG01, RG04, RG06, RG13, RG14 | NOT RUN |
| RE3-A35 | RE4-U34 | RG14, RG01, RG12 | NOT RUN |
| RE3-A36 | RE4-U33 | RG14 | NOT RUN |
| RE3-A37 | RE4-U37 | RG05, RG06, RG07, RG08, RG09, RG10, RG11, RG14 | NOT RUN |
| RE3-A38 | RE4-U31 | RG10, RG11, RG13, RG14 | NOT RUN |

| RE04 ID | Owning gaps | Status |
|---|---|---|
| RE4-U01 | RG01, RG13, RG14 | NOT RUN |
| RE4-U02 | RG01, RG14 | NOT RUN |
| RE4-U03 | RG01, RG04, RG14 | NOT RUN |
| RE4-U04 | RG03, RG14 | NOT RUN |
| RE4-U05 | RG02, RG05, RG08 | NOT RUN |
| RE4-U06 | RG02, RG03, RG04, RG05, RG07 | NOT RUN |
| RE4-U07 | RG01, RG04, RG07 | NOT RUN |
| RE4-U08 | RG01, RG04, RG08 | NOT RUN |
| RE4-U09 | RG05, RG07, RG13 | NOT RUN |
| RE4-U10 | RG05, RG07, RG13 | NOT RUN |
| RE4-U11 | RG05, RG14 | NOT RUN |
| RE4-U12 | RG05, RG06, RG08 | NOT RUN |
| RE4-U13 | RG05, RG06, RG14 | NOT RUN |
| RE4-U14 | RG06, RG05, RG08 | NOT RUN |
| RE4-U15 | RG06, RG11 | NOT RUN |
| RE4-U16 | RG05, RG06, RG13, RG14 | NOT RUN |
| RE4-U17 | RG03, RG04, RG05, RG07 | NOT RUN |
| RE4-U18 | RG03, RG04, RG05, RG07, RG08 | NOT RUN |
| RE4-U19 | RG01, RG04, RG07, RG08 | NOT RUN |
| RE4-U20 | RG04, RG05, RG08, RG12 | NOT RUN |
| RE4-U21 | RG01, RG04, RG05, RG08 | NOT RUN |
| RE4-U22 | RG02, RG09, RG08 | NOT RUN |
| RE4-U23 | RG10, RG14 | NOT RUN |
| RE4-U24 | RG10, RG07 | NOT RUN |
| RE4-U25 | RG10, RG07, RG11 | NOT RUN |
| RE4-U26 | RG11, RG08 | NOT RUN |
| RE4-U27 | RG04, RG07, RG12 | NOT RUN |
| RE4-U28 | RG12, RG14 | NOT RUN |
| RE4-U29 | RG05, RG06, RG07, RG08, RG09, RG13 | NOT RUN |
| RE4-U30 | RG01, RG04, RG06, RG13, RG14 | NOT RUN |
| RE4-U31 | RG10, RG11, RG13, RG14 | NOT RUN |
| RE4-U32 | RG14 | NOT RUN |
| RE4-U33 | RG14 | NOT RUN |
| RE4-U34 | RG14, RG01, RG12 | NOT RUN |
| RE4-U35 | RG14, RG05 | NOT RUN |
| RE4-U36 | RG14 | NOT RUN |
| RE4-U37 | RG05, RG06, RG07, RG08, RG09, RG10, RG11, RG14 | NOT RUN |
| RE4-U38 | RG14 | NOT RUN |

## Appendix B. Preserved source acceptance oracles

Original scenario rows extracted unchanged from the four provided Markdown files. Preserve source references and fixture conditions; resolve contradictions explicitly rather than merging different numerical examples. The research trace above assigns responsibility, not execution.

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

## Final disposition

Research 05 source-gap document completed for the selected scope. Mechanical document checks: 14 gap groups; exact 24 task subjourneys; 98 predecessor acceptance IDs (28+32+38) and 38 RE04 IDs mapped; all 136 original acceptance rows preserved. Decimal arithmetic checks for the cited receipt, refund, swap, allocation, EAC, cheque, forecast and commission examples passed as document fixtures only. No application tests run. The selected source excerpts and prior research are sufficient to identify owner-level implementation direction; the canonical pack and common foundation must still close the exact source/DDL/contract/permission and policy gates in §11. No claim of full repository audit, signed financial vectors, runtime readiness or production compliance. No repository changes. Next: Real Estate Development Requirements & Technical Design Pack; then minimal Industry Foundation reconciliation and final design freeze before authorized implementation.
