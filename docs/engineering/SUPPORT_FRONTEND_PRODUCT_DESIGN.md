# Module 29 — Helpdesk & Customer Support: Frontend Product & Implementation Specification

- **Module ID**: `support` (Module 29)
- **Canonical Pack**: `docs/modules/29_ERP_SAAS_HELPDESK_CUSTOMER_SUPPORT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- **Backend Handoff**: `docs/engineering/SUPPORT_BACKEND_FRONTEND_HANDOFF.md`
- **Accepted Backend Baseline**: `f4962e131e29467db785ebb1aae0a3e54a811fa9`
- **Navigation Category**: `sales` (`المبيعات والعملاء` / `Sales & Customers`)

---

## 1. Product Philosophy & Core Laws

1. **One Customer Problem, One Coherent Case**: Channels (WhatsApp, Email, Phone, Portal, Web, Manual) are transport containers around a single Case (`SupportCase`). Switching channels does not fragment the case.
2. **Small Company First, Enterprise Depth Optional**: A small company can immediately create a case (`+ إنشاء حالة جديدة`), assign/claim it, reply to the customer, resolve it, and close it without configuring routing rules, SLA calendars, or queues.
3. **Strict Separation of Concerns**:
   - List/Inbox views are strictly for browsing, filtering by work perspective, and launching actions.
   - Quick creation (New Case, Phone Log, Escalation, Known Issue, Template, SLA Override, Handoff) happens in focused Modal Dialogs (`Dialog`) or dedicated Case Workspace (`/support/cases/:caseId`).
   - **Customer Reply** vs **Internal Note** are structurally and visually separated commands (`POST /reply` vs `POST /internal-notes`). An internal note can never be sent as a customer reply.
4. **Canonical Lifecycle vs `WaitingOn`**:
   - Lifecycle states: `New` → `Open` → `Resolved` → `Closed` (plus terminal `Cancelled`, `Merged`).
   - `WaitingOn` (`Customer`, `InternalTeam`, `ThirdParty`, `None`) is an independent operational dependency on an `Open` case—never presented as a separate authoritative status.
5. **Authoritative Downstream Handoffs**:
   - Service, Quality, Sales Return, Payments Refund Review, and CRM Referral handoffs show distinct stages (`Requested`, `InProgress`, `Completed`, `Rejected`, `Failed`) and authoritative `LinkedObjectType` / `LinkedObjectId`.
   - Support handoff completion means only that the owner object was created—never that a refund was paid, a return was received, or a field visit was finished.

---

## 2. Discovery Gate & Pre-Code Card Summary

| Workspace / Surface | Primary Actor | Core Job to Be Done | System-Derived Defaults | Server-State Freshness Contract |
|---|---|---|---|---|
| **Support Overview** (`/support`) | Support Manager / Lead | Assess backlog, SLA breaches/at-risk, overloaded queues, CSAT, and jump to actionable cases | Active tenant, 30-day reporting window | `PostgreSQL/API only` via TanStack Query (`queryKeyFactory`); invalidated on case/SLA mutations |
| **Agent Inbox** (`/support/inbox`) | Support Agent | Find next case by work perspective (All, Mine, Unassigned, Critical, Open, Resolved, Closed), claim or create case | Tenant, current actor ID, active Legal Entity | Paginated list (`page`, `pageSize`, `status`); invalidated on create, claim, assign, status, reply |
| **Case Workspace** (`/support/cases/:caseId`) | Support Agent / Supervisor | Inspect timeline, reply vs internal note, triage, SLA, references, phone log, handoffs, AI assist, resolve/close | Tenant, case ID, channel, legal entity | Case details + sub-resources (`sla`, `references`, `handoffs`, `escalations`, `history`, `relations`, `phone-interactions`); invalidated on mutation |
| **Queues & Routing** (`/support/queues`) | Agent / Supervisor | View queue workload, atomic `Assign Next`, set agent presence/capacity, preview & commit routing | Tenant, current agent ID | Queues + queue worklist + presence; invalidated on assign-next, route, presence update |
| **SLA & Escalations** (`/support/sla`) | Supervisor / Manager | Monitor at-risk/breached SLAs, trigger SLA monitor, execute audited SLA override, manage escalations | Tenant, actor ID | `sla/at-risk` + case SLA/escalations; invalidated on monitor, override, escalation transition |
| **Knowledge & Known Issues** (`/support/knowledge`) | Agent / Knowledge Admin | Search Arabic/English KB, manage article/version lifecycle, manage reply templates & known issues | Active UI locale (`ar`/`en`) | Search + articles + templates + known issues; invalidated on publish/retire/create |
| **Reports & Drill-Through** (`/support/reports`) | Support Manager | Review authoritative KPIs with definitions and drill through to underlying cases | 30-day window | `reports/summary` + `reports/{metricCode}/cases` |
| **Support Admin** (`/support/admin`) | Support Admin / Privacy Officer | Resolve & link external identities, grant portal scopes, privacy export/legal hold/redact, legacy import | Active Legal Entity | Authoritative API calls; legal hold blocks redaction |
| **Customer Portal** (`/support/portal`) | External Customer (Requester / B2B AccountAdmin) | Create case, view authorized cases, reply, attach ready files, search public KB, submit CSAT | Authenticated `external_identity_id` claim | Portal-scoped endpoints only; internal notes strictly excluded |

---

## 3. Identified Backend Contract Gaps & Smallest Safe Corrections

During Discovery Gate inspection of `backend/Modules/Support/SupportModule.cs` and `backend/Core/AI/AiToolLayer.cs`:
1. **Missing Read Endpoints for Case Sub-collections & Operational Lists**:
   - `SupportModule.cs` exposes write endpoints for `references`, `phone-interactions`, `handoffs`, `escalations`, `categories`, `templates`, `known-issues`, `knowledge/articles`, `external-identities`, `portal/access-scopes`, `history`, `relations`, `csat`, and `presence`, but lacked corresponding `GET` endpoints to read them after page reload.
   - **Resolution**: Add minimal, tenant-isolated, permission-checked `GET` endpoints in `SupportModule.cs` and read methods in `SupportRepository` / `SupportOperationalRepository`, plus expose `LegalEntityId`, `CategoryId`, `WaitingOn`, `ResolutionCode`, `ResolutionNotes`, `PublicResolution` on `SupportCaseDetails` (via a backward-compatible `CaseMetadata` record so existing `SupportCaseSummary` tests remain untouched).
2. **Unexposed `IAiToolLayer` HTTP Endpoints**:
   - `IAiToolLayer` (`DeterministicAiToolLayer`) is implemented and registered in DI (`Core.Ai`), but no HTTP routes expose it to the frontend.
   - **Resolution**: Add thin, permission-guarded `POST /api/v1/support/cases/{caseId}/ai/{summarize|classify|draft-reply|translate|duplicates|known-issues|handoff-summary}` endpoints in `SupportModule.cs` delegating directly to `IAiToolLayer` with real case/knowledge context and `HumanReviewRequired` enforcement.

---

## 4. Authentic Arabic Market Terminology

| Concept | Approved Arabic Term | Forbidden Literal Term |
|---|---|---|
| Support Case | **حالة دعم / تذكرة دعم** | حالة الدعم الحرفية / كيس |
| Internal Note | **ملاحظة داخلية (للفريق فقط)** | تعليق سري |
| Customer Reply | **رد للعميل** | إرسال رسالة عامة |
| Waiting On | **بانتظار (العميل / الفريق الداخلي / طرف خارجي)** | قيد الانتظار كحالة مستقلة |
| First Response SLA | **هدف الاستجابة الأولى** | وقت الرد الأولي |
| Resolution SLA | **هدف الحل النهائي** | وقت الإنهاء |
| SLA Breach | **تجاوز اتفاقية مستوى الخدمة** | كسر الاتفاقية |
| Escalation | **تصعيد الحالة** | رفع التذكرة |
| Business Handoff | **إحالة تشغيلية (للخدمة / الجودة / المبيعات / المدفوعات / CRM)** | تسليم يدوي |
| Known Issue | **مشكلة معروفة** | خطأ شائع |
| Legal Hold | **حجز قانوني (تجميد الحذف والتنقيح)** | قفل قانوني |
| Redaction | **تنقيح وحجب البيانات الحساسة** | مسح البيانات |
