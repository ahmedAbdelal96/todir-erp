# TODIR ERP Domain Safety & Business Invariants

This manual codifies the non-negotiable domain rules derived from `/PRODUCT_ENGINEERING_PRINCIPLES.md`. A frontend violation of these rules becomes an accounting, legal, or inventory corruption defect.

---

## 1. Monetary Precision & Arithmetic Invariants

1. **Zero Floating-Point Math**:
   - JavaScript `Number` cannot represent decimal fractions accurately (`0.1 + 0.2 === 0.30000000000000004`).
   - All financial amounts travel between API and UI as exact decimal strings (e.g. `"1250.50"`).
   - The backend is the single authority for totals, tax calculations, discounts, and currency revaluations. Never calculate tax or document totals on the frontend and send them as authority.
2. **Missing vs Zero Invariant**:
   - `0.00` is a valid financial quantity (e.g. Zero-Rated Tax, or 0 balance).
   - `null` or `undefined` means "Not Set" or "Missing Data".
   - The UI must render missing amounts as an em-dash (`"—"`), never as `0.00`.
3. **Currency Invariants**:
   - Never hardcode a currency code (`"EGP"`, `"SAR"`, `"USD"`).
   - Displayed currency must come from the backend DTO (`currencyCode`) or active legal entity base currency.

---

## 2. Immutability of Posted Records

1. **Draft vs Posted**:
   - **Draft records (`DRAFT`)**: Can be edited and permanently deleted.
   - **Approved / Posted records (`POSTED`, `FINALIZED`, `CONFIRMED`)**: Strictly **immutable**.
2. **Correction Path**:
   - Once a journal entry is posted, an invoice finalized, or a stock movement confirmed, the UI must **never** offer a Delete button.
   - The UI offers the business-proper correction mechanism:
     - Posted Invoice -> **Credit Note (`إشعار دائن`)** or **Debit Note (`إشعار مدين`)**.
     - Posted Journal -> **Reversal (`عكس القيد`)**.
     - Confirmed Stock Movement -> **Inventory Adjustment (`تسوية مخزنية`)**.
3. **Mandatory Reason Capture**:
   - Any reversal or correcting adjustment dialog must require an explicit Arabic business reason that gets recorded in the backend Audit Trail.

---

## 3. Supply Chain & Inventory Tracking Invariants

1. **Physical Receipt Eligibility**:
   - Goods Receipts (`إذن استلام بضاعة`) are strictly for physical, stock-tracked goods.
   - **Service Lines & Non-Stock Items**:
     - Must NOT receive an inventory quantity.
     - Must NOT require a Warehouse or Location.
     - Must NOT create stock movements.
     - Must NOT appear in physical receipt dialogs.
   - The frontend must never classify stock eligibility via client heuristics like `productVariantId != null`. Eligibility comes strictly from authoritative backend catalog/inventory classification (`isStocked`, `receiptEligible`, `lineType`).

---

## 4. Multi-Tenant Isolation & Cache Invariants

1. **Tenant ID is an Internal Security Boundary**:
   - The client never selects, sends, or modifies `TenantId`. Tenant identity is bound server-side from the authenticated session.
   - `LegalEntityId` is passed explicitly only when operating in multi-company business workflows.
2. **Cache Eviction on Context Switch**:
   - When a user logs out, switches company/legal-entity, or switches tenant, the entire TanStack Query cache must be cleared immediately (`queryClient.clear()`).
   - Cross-tenant data leakage in UI caches is a critical security violation.

---

## 5. Concurrency & Idempotency

1. **Idempotency Keys**:
   - All mutating operations (creating orders, posting payments, qualifying leads) must send an `Idempotency-Key` HTTP header (UUID v7 or client-generated unique key).
2. **Double-Click Protection**:
   - Primary action buttons must immediately enter a disabled/loading state on the first click to prevent duplicate submissions.
3. **Optimistic Concurrency**:
   - Documents carrying a `version` or `rowVersion` field must send it back on update.
   - On concurrency conflict (`409 Conflict`), display a clear Arabic message: `تم تحديث هذا السجل بواسطة مستخدم آخر. يرجى تحديث البيانات.` without losing unsaved form inputs if possible.

## 5. Analytical Decision Workspaces (Enterprise Analysis Standard)

Every analytical or decision-support screen in TODIR ERP must enforce these invariants:

1. **Decision-First Hierarchy**: Surface prioritized recommendations and actionable decisions above raw supporting tables. Never bury recommendations beneath multi-hundred-row evidence grids.
2. **Self-Explanatory Business Language**: Never expose internal technical concepts (`sourceWatermark`, `ruleCode`, `snapshotId`, `algorithm`, `UTC` cutoffs). Map rule codes and warning codes to plain Arabic and English business explanations.
3. **Rule of Three & Progressive Disclosure**: Show at most 3 headline financial indicators at first glance, placing secondary metrics in a compact supporting strip and detailed breakdowns in tabs/drawers.
4. **Explicit 12-State Separation**: Never collapse failed requests, unauthorized resources (`403`), unavailable resources (`404`), queued/processing runs, cancelled runs, or sampled evidence into a misleading "No recommendations" empty state. Only a `200 OK` completed response with an empty array may show a genuine empty state.
5. **Lifecycle & Scoped Cache Safety**:
   - Query published resources (`result`, `evidence`, `recommendations`) ONLY after run status is `Completed` AND the user holds the specific resource permission.
   - Evaluate permissions fail-closed (`?? false` against `effectiveAccess`, never `?? true`).
   - Invalidate scoped history when a run transitions to a terminal state (`Completed`, `Failed`, `Cancelled`).
   - Scope all query keys by `tenantId`, `legalEntityId`, and permission fingerprint; clear selected run state, drawers, dialogs, and cursor page maps on scope/permission transitions.
   - Use `useInfiniteQuery` (or cursor-keyed page maps) for paginated history and evidence so refetches refresh pages cleanly without duplicating rows.
   - Preserve the request `idempotencyKey` across uncertain retries of the same request signature; generate a new key only for a genuinely new request.
6. **Financial Precision, Multi-Currency & Neutral Polarity**: Group multi-currency metrics by `currency` without omitting secondary currencies or aggregating across currencies; distinguish gross debit, due/overdue debit, open credit, and signed net positions; never convert missing amounts or counts to `0`, never perform JavaScript float math, and never color signed net positions green/red or attach safety/shield icons to imply numerical sign equals financial health.
7. **Canonical Evidence Identity & Prose Formatting**: Match recommendations to evidence strictly via canonical pipe-separated source identities (`sourceType|sourceItemId`), failing closed as incomplete when missing—never fall back to approximate party-name or display-reference matching when canonical IDs exist. Legacy snapshots without canonical references must examine the complete bounded evidence population (up to the 500-row total budget including preloaded pages, with repeated-cursor detection) before accepting a display-reference match as unambiguous, failing closed if incomplete, truncated at 500, or duplicated. Never render raw unformatted decimal strings (e.g. `100000.000000 EGP`) in business prose; format structured amounts via `MoneyDisplay`. Count distinct identified customers strictly by authoritative `partyId` (never deduplicate by `partyLabel`), and count missing-ID recommendations separately as unidentified.
8. **Resilient Submission, Failure & Cancellation Semantics**: Scope pending uncertain submissions (`sessionStorage`) by `actorId`, `membershipId`, `tenantId`, `legalEntityId`, and request signature so network interruptions preserve the exact `idempotencyKey` across reloads without leaking across actors/entities. Respect authoritative `existing` and `status` returned on retry; if recovery fails with `analysis.processing_paused`, preserve the uncertain identity without falsely claiming rejection. Map known operational problem codes (`analysis.processing_paused`, `analysis.admission_capacity`, `analysis.idempotency_conflict`, `analysis.cursor_invalid`, `analysis.dataset_limit_reached`, `analysis.module_unavailable`) to plain business explanations and supported recovery actions without exposing raw codes or worker internals. Track cooperative cancellation (`CancellationRequested`) separately from confirmed `Cancelled` and completion-winning-the-race.
9. **Compact Tables, Accessible Live Status, Mobile & Real-Stack Discipline**: Use auto-height governed `Table` primitives for short history lists and wide-column tables, deduplicating paginated rows by stable ID (`run.id` / canonical evidence ID). Announce queued, running, cancelled, and recovery transitions via `aria-live="polite"` status regions. Verify actual interactive workflows (inspection, evidence drawer, review submission) on 390px mobile RTL without horizontal overflow. Wait for completed content (never loading skeletons) before capturing screenshots, and strictly separate real PostgreSQL/backend runtime proof from controlled browser fault simulations (`page.route`).
