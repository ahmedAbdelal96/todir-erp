# 35 — Compliance Requirements and Technical Design Pack

**Status:** Product Owner approved bounded REL-1 capability. Engineering implementation is in progress. This pack does not approve statutory content or production activation.

## 1. Purpose and users

Compliance owns country-specific preparation and exchange of finalized business documents with tax or other public authorities. Finance operators inspect submission status, correct rejected documents through the owning Invoicing workflow, and reconcile authority identifiers. Platform operators configure protected provider references. The initial capability is Egypt B2B eInvoicing. B2C eReceipt and other country/provider adapters are deferred.

## 2. Ownership and boundaries

- Compliance owns regulatory submission operations, country/provider configuration references, signed payload provenance, ETA submission/document identifiers, regulatory state, validation/rejection details, cancellation requests and reconciliation evidence.
- Tax owns tax rules, approved country-pack statutory content, tax calculation and immutable invoice tax snapshot inputs. Compliance consumes these facts and never recalculates them.
- Invoicing owns invoice lifecycle, immutable financial document and correction lineage. Compliance consumes `InvoiceComplianceSnapshotContract` through the public owner capability and existing `InvoiceComplianceRequestedV1` Outbox event. Compliance never updates Invoice rows, amounts, tax facts, numbering, journal postings, or Subledger records.
- Platform owns authentication/authorization, tenant context, secret storage/resolution, audit, durable Outbox/Inbox, worker host and network policy. Compliance stores opaque secret references only.
- Provider-specific ETA payloads and codes stay inside the Egypt adapter. Country-neutral submission lifecycle and contracts stay inside Compliance.
- No synchronous government request occurs inside an invoice or Compliance database transaction. Cross-schema SQL and direct access to another module's DbContext/tables are forbidden.

## 3. Supported B2B document scope

MVP maps finalized customer invoices and Invoicing-owned credit/debit corrections that reference a previously submitted/accepted invoice. It supports the ETA B2B eInvoicing document types configured by the currently approved ETA document type/version metadata. It does not invent product/service codes, tax types/subtypes, rates, exemptions, legal text, registration identifiers or effective dates. Unsupported snapshot facts or missing reviewed country content fail closed with actionable validation issues.

The adapter is versioned against the current official ETA SDK. Its testable contracts include taxpayer-system OAuth client credentials, signed JSON document submission, submission/document UUID reconciliation, document status retrieval, cancellation in ETA's allowed period and correction through referenced credit/debit documents. Regulatory cancellation remains separate from internal invoice cancellation. Credit/debit facts originate from Invoicing and cannot alter the original immutable document.

## 4. Lifecycle and state model

`NotRequired → Ready → Prepared → Submitting → Submitted → Valid | Invalid | Rejected | CancelPending → Cancelled`

`Unknown` is an explicit state when a transport outcome is uncertain. It blocks blind replay until reconciliation by ETA identifiers or stable internal document identity. `FailedRetryable` is allowed only when the adapter can prove no external effect occurred or ETA explicitly permits retry. `Invalid`/`Rejected` never changes financial invoice facts. Retrying validation or correcting content requires a new Invoicing-owned correction document where legally applicable.

Every operation has tenant, legal entity, invoice, provider, country-pack version, immutable snapshot hash, stable idempotency identity, actor/system provenance, timestamps and correlation. Unique constraints prevent duplicate submission operations for the same tenant/legal entity/invoice/operation. External calls use leases/fencing so two workers cannot make the same effect concurrently. Unknown-after-call must not be resent automatically.

## 5. Country adapter contracts

`IInvoiceComplianceCountryAdapter` provides provider capability metadata, snapshot validation, mapping to a country document, signing, submission, status reconciliation and cancellation. Registration is by country and effective adapter version. The provider-neutral contract exposes stable internal IDs, opaque external IDs, normalized state, bounded safe issue codes and sanitized timestamps. Raw credentials, access tokens, certificate bytes and unbounded provider messages are never returned to callers.

The Egypt ETA adapter owns document transformation and ETA HTTP shape. `IComplianceDocumentSigner` accepts canonical document bytes and a protected certificate/key reference. The signer produces CMS/CAdES-BES with `SigningCertificateV2`, SHA-256, and an embedded certificate. A generated self-signed certificate verifies locally. Production signing still requires a suitable authorized ETA eSeal/natural-person X.509 certificate and protected key custody. The host must supply the `IPlatformProtectedValueResolver` through a protected configuration provider. Compliance stores only opaque `platform-secret://` and `platform-certificate://` references. Platform resolves a reference only when the caller supplies the matching tenant and legal entity; reference possession alone is not authorization, and protected configuration keys are scoped by both IDs plus a digest of the reference. The default ETA mapping profile remains unconfigured and fail-closed. A synthetic test-only mapping profile exercises serialization and correction lineage without granting statutory validity.

## 6. Persistence and security

Compliance owns exactly one `business_compliance` schema. It stores provider configuration (country/entity, environment, client ID/reference, certificate reference, adapter/version and enabled state), submission operation, snapshot hash, immutable prepared payload hash, external identifiers, state history/audit and bounded validation issues. It stores no plaintext secret or private key. Raw signed payload retention is limited to the requirement approved by the country pack and must use the existing private file/secret platform if retained.

All tenant-owned rows enable and FORCE RLS. Every read/write requires trusted tenant context and legal-entity authorization. Missing tenant denies. The database runtime role cannot bypass RLS. Configuration changes are permission-gated, audited and effective-dated. Document status read accepts the dedicated `compliance.read` permission or the existing `invoicing.regulatory_details` permission used by accepted invoice-detail roles. Submit, reconcile, cancel, configure and audit remain separate Compliance permissions. Cancellation requires explicit authorized actor/reason and the owning invoice's current state is rechecked through Invoicing contract.

## 7. APIs and UX

Compliance APIs configure/list country provider status, inspect an invoice's regulatory status/history, request controlled submission/reconciliation, and request cancellation where valid. Every route is tenant/legal-entity scoped and fail-closed. Invoicing remains the invoice detail route and may display the Compliance read contract. Arabic and English distinguish `غير مُرسل`, `قيد الإرسال`, `تم الاستلام`, `قيد التحقق`, `صحيح`, `مرفوض`, `غير صالح`, `ملغي`, `نتيجة غير مؤكدة`, and `غير متاح`; labels are mapped to actual owner states and reviewed against glossary. Provider acceptance (HTTP 202) is not labeled legally valid. A submission rejection is not an invoice cancellation. UI offers a next action only where a valid owner operation exists.

## 8. Failure, concurrency and replay

- Token expiry renews through ETA identity service; secrets and tokens remain server-side.
- HTTP 400/401/403 and validation rejection are durable, classified outcomes; operator-facing detail is sanitized.
- Rate limit/transient response uses bounded delay and honors server retry guidance where present.
- Timeout/reset after request dispatch yields `Unknown`, with no automatic duplicate POST. Reconcile via ETA submission/document lookup by returned UUID or submitted internal ID. If reconciliation cannot establish outcome, preserve Unknown and require controlled follow-up.
- ETA's duplicate response is handled as a reconciliation signal, never as proof that a document is accepted or valid.
- Duplicate Outbox delivery and concurrent workers converge through Inbox idempotency and durable dispatch fencing.
- Reconciliation and cancellation use separate durable operation leases, actor-scoped audit records, and attempt history. Duplicate cancellation and stale/invalid transitions are rejected or return the existing terminal result without creating a second external effect. Cancellation responses remain `CancelPending` until status reconciliation confirms `Cancelled`.
- Country-pack or document-type version changes do not rewrite historical submissions.

## 9. Development seed and test scenarios

No real taxpayer identifiers, ETA credentials, statutory rates or official responses are seeded. Development may seed disabled synthetic configuration and explicit non-statutory fixtures only. Required tests cover schema mapping, missing-code fail-closed behavior, canonicalization/signature vectors, config secret redaction, tenant/entity denial, snapshot hash immutability, same-key replay, conflicting replay, concurrent claim fencing, accepted/rejected/partial submissions, 202 pending versus final valid, status reconciliation, timeout Unknown/no replay, bounded retry, cancellation window/error, credit/debit lineage, audit, and exact fixture cleanup. A real-stack test uses a controlled local HTTP ETA contract double; it must not call ETA.

## 10. Acceptance scenarios

1. Finalized customer invoice emits a durable request; Compliance consumes the immutable snapshot, preserves the financial hash, maps/signs a contract-valid test document, and records a fake provider 202 submission and identifiers without calling ETA.
2. Duplicate event and concurrent workers create one durable operation and one provider effect. Conflicting payload for the same identity is rejected.
3. Fake provider returns partial document rejection; accepted and rejected items remain separately represented and no invoice financial state changes.
4. Fake provider accepts the request but the response is lost; state becomes Unknown, retry does not resubmit, and reconciliation later discovers the existing external document.
5. Status changes to valid/invalid/rejected through reconciliation, with distinct Arabic/English UI state and no claim that initial 202 meant valid.
6. Authorized cancellation is sent once only in allowed state; expired window and referenced-document constraints are surfaced. Credit/debit corrections reference the original external identity and use immutable Invoicing snapshots.
7. Cross-tenant/entity reads and mutations are denied; protected credentials are never returned/logged; revoked permissions deny direct API calls.
8. Missing/unreviewed Egyptian statutory pack/codes block production submission without fabricating tax data.

## 11. External gates and deferred scope

Engineering tests do not grant ETA access. Official taxpayer profile, intermediary authority if used, Client ID/secret, real eSeal certificate/key custody, approved statutory country-pack content and accountant/tax/legal applicability review, ETA sandbox acceptance, production approval and operator network/secret configuration are external acceptance gates. B2C eReceipt, other countries, payment gateways, generic provider marketplaces and customer provisioning are outside this bounded REL-1 pack.

## 12. Definition of Done

Backend/API/Worker/Database/seed contracts, RLS/authorization, durable external-effect safety and owner boundaries pass focused tests. ETA adapter contracts pass against local fakes and have no claim of official acceptance. Frontend shows truthful persisted status in Arabic/English through real APIs. Controlled Development fixtures reconcile exactly and clean up. Invoicing financial snapshots and owner state are unchanged by Compliance. Documentation and the commercial acceptance register identify every external gate. No `MODULE COMPLETE` claim is made until the complete module lifecycle and human Product/UX approval close.

## Current REL-1 implementation status

The Compliance module, API/Worker composition, Platform protected-value resolver, generated-certificate CAdES-BES signer, status/submission/configuration/reconciliation/cancellation routes, Worker Inbox consumer, Arabic/English states, correction-source snapshot field, and durable attempt/history/operation-lease persistence are implemented. Local CAdES verification, focused provider tests, API and Worker builds, the manifest ownership test, canonical `todir` PostgreSQL RLS/persistence tests, and controlled R1-02 evidence pass. Test-only PostgreSQL acceptance rows and append-only attempt/history are retained under unique test identities because the runtime role cannot delete audit-linked records. No financial invoice/journal facts were changed by Compliance. Synthetic ETA mapping exists only in tests; production mapping remains fail-closed pending reviewed statutory content. Section 20 of the commercial release master plan supersedes earlier open status: a persisted Invoicing Outbox envelope was published through local RabbitMQ to the real Worker consumer and durable Inbox; the scoped API permission matrix passed; and an authenticated real-stack browser rendered persisted `CancelPending` state and localized safe error in Arabic RTL and English LTR. These tests do not establish official ETA acceptance. The browser harness reuses the deterministic finalized acceptance invoice rather than an exhaustible unsubmitted-invoice pool. No official ETA request was issued.

## REL-1 final local acceptance evidence

The RabbitMQ gate correlated persisted Outbox message `01a29983-0bdf-7465-ae87-d4cd8817293b`, finalized invoice `01a29983-0a38-7953-92e4-3b505443ffa0`, durable Inbox endpoint `compliance.invoice-submission`, and persisted Compliance submission `01a29992-7d55-75af-9cb2-96bc93f343a5`; repeat delivery caused no duplicate submission. The route permission gate used persisted operator/read-only identities and DB-backed permission lookup, with test authentication claims; real cookie login/session scope was separately verified by the browser runner. The browser screenshots and exact test caveats are recorded in master plan section 20. This evidence is local contract/runtime acceptance only.

## Official source register

- [ETA taxpayer-system OAuth](https://sdk.invoicing.eta.gov.eg/api/01-login-as-taxpayer-system/) defines client-credentials access tokens, Basic client authentication, and expiry behavior.
- [ETA document serialization](https://sdk.invoicing.eta.gov.eg/document-serialization-approach/) defines recursive invariant-uppercase property names, quoted simple values, and special JSON array-name serialization.
- [ETA signature creation](https://sdk.invoicing.eta.gov.eg/signature-creation/) defines canonicalization, SHA-256 and embedded CAdES-BES signature creation.
- [ETA Invoice v1.0](https://sdk.invoicing.eta.gov.eg/documents/invoice-v1-0/) specifies issuer/receiver identities, invoice type/version, coding fields, signatures and validation requirements.
- [ETA document submission](https://sdk.invoicing.eta.gov.eg/einvoicingapi/01-submit-documents/) specifies the signed `documents` array, 202 asynchronous validation, identifiers and duplicate response.
- [ETA Search Documents](https://sdk.invoicing.eta.gov.eg/einvoicingapi/16-search-documents/) and [Get Document](https://sdk.invoicing.eta.gov.eg/einvoicingapi/08-get-document/) define status and internal/external identifier reconciliation.
- [ETA cancellation](https://sdk.invoicing.eta.gov.eg/einvoicingapi/02-cancel-document/) defines the authority cancellation operation and time constraints.

These SDK references define technical contracts. They do not approve a taxpayer's data, applicable statutory content, eSeal, legal policy, or official sandbox acceptance.
