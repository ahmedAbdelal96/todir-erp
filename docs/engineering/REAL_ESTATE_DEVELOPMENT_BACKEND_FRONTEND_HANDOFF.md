# Real Estate Development (R01–R06) Backend → Frontend Handoff

Canonical pack: `docs/modules/34_ERP_SAAS_REAL_ESTATE_DEVELOPMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`

Scope: **R01–R04 Backend & PostgreSQL (`BACKEND COMPLETE — R01–R04 API HANDOFF`)**.
Sections below cover the implemented backend paths through R08 and the R09 handover recording path. Legal effectiveness, property billing issuance, cheque recognition, concession posting, release and refund liability retain their recorded specialist gates. R10 coverage is described below.

---

## 1. Base Route, Authentication, Idempotency & Concurrency

- **Base prefix**: `/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}`
- **Authentication**: Cookie session + `X-CSRF-TOKEN` header (obtained from `GET /api/v1/auth/csrf` and `POST /api/v1/auth/login`).
- **Module Lifecycle Enforcement**: All routes enforce `real-estate-development` entitlement and tenant/legal-entity activation (`403 realestate.module_unavailable` when disabled/unentitled).
- **Idempotency** — Real Estate writes require `Idempotency-Key` (1–200 characters) except `/identities` and `/holds/expire`. Offer and amendment previews have no persisted effect. Preserve the key, user, scope and exact payload through timeouts. Changed requests conflict. See the owner-specific conflict codes and shorter instrument key limit below.
- **Optimistic Concurrency**: Versioned mutations (`verify-authority`, `release`, `properties/{unitId}/revisions`, `holds`, `reservations`, `claims/{id}/release`, `reservations/{id}/deposit`, `reservations/{id}/cancel`, `reservations/{id}/dispute`, `holds/{id}/confirm`, `offers/{id}/revisions`, `offers/{id}/withdraw`) require `expectedVersion` / `expectedRevision` / `expectedDevelopmentVersion` / `expectedSnapshotFingerprint` and return `409 realestate.stale_version` or `409 realestate.offer_preview_stale` on mismatch.

---

## 2. Mapping to Frontend Journeys (RE-UX01 – RE-UX05)

| Journey | Scenario | Primary Backend Endpoints |
|---|---|---|
| `RE-UX01` | T01 — Development & Property Setup | `GET/POST /developments`, `GET /developments/{id}`, `GET/POST /developments/{id}/locations`, `POST /developments/{id}/properties`, `GET/POST .../properties/{unitId}/revisions`, `POST .../verify-authority`, `POST .../release`, `GET .../properties/{unitId}/rights`, `POST /property-rights` |
| `RE-UX02` | T02 — Find Available Property | `GET /properties/availability`, `GET /properties/{unitId}` |
| `RE-UX03` | T03 — Pricing, Payment Plans & Offers | `GET/POST /price-lists`, `GET /price-lists/{id}`, `POST /price-lists/{id}/revisions`, `POST /price-lists/{id}/publish`, `GET/POST /payment-plan-templates`, `GET /payment-plan-templates/{id}`, `POST /payment-plan-templates/{id}/revisions`, `POST /payment-plan-templates/{id}/publish`, `POST /offers/preview`, `GET/POST /offers`, `GET /offers/{id}`, `POST /offers/{id}/revisions`, `POST /offers/{id}/issue`, `POST /offers/{id}/withdraw` |
| `RE-UX04a` | T04 — Customer Inquiry & EOI | `GET/POST /interests`, `GET /interests/{id}`, `POST /interests/{id}/qualify`, `POST /interests/{id}/close` |
| `RE-UX04b` | T05 — Reservation & Deposit | `POST /holds`, `GET /holds/{claimId}`, `POST /holds/{claimId}/confirm`, `POST /holds/expire`, `GET/POST /reservations`, `GET /reservations/{id}`, `POST /reservations/{id}/deposit`, `POST /reservations/{id}/cancel`, `POST /reservations/{id}/dispute`, `POST /claims`, `POST /claims/{claimId}/release` |
| `RE-UX05` | T06 — Sales Contract Registration | `GET/POST /contracts`, `GET /contracts/{id}`, `GET /contracts/{id}/installments` |

---

## 3. Authoritative Endpoints & Contracts

### 3.1 R01 — Developments, Hierarchy, Properties, Specifications, Authority & Release

| Method & Path | Permission | Query / Request | Response (`200`/`201`) |
|---|---|---|---|
| `GET /identities` | `realestate.development.read` | — | `DevelopmentIdentityDto[]` |
| `POST /identities` | `realestate.development.create` | `CreateDevelopmentIdentityRequest` | `DevelopmentIdentityDto` |
| `GET /developments` | `realestate.development.read` | — | `RealEstateDevelopmentDto[]` (bounded 201) |
| `POST /developments` | `realestate.development.manage` | `CreateRealEstateDevelopmentRequest` | `RealEstateDevelopmentDto` (`201`) |
| `GET /developments/{developmentId}` | `realestate.development.read` | — | `RealEstateDevelopmentDto` |
| `GET /developments/{developmentId}/locations` | `realestate.property.read` | — | `PropertyLocationDto[]` |
| `POST /developments/{developmentId}/locations` | `realestate.property.manage` | `CreatePropertyLocationRequest` | `PropertyLocationDto` (`201`) |
| `POST /developments/{developmentId}/properties` | `realestate.property.manage` | `CreatePropertyUnitRequest` | `PropertyUnitDto` (`201`) |
| `GET /properties/{unitId}` | `realestate.property.read` | — | `PropertyDetailDto` (no customer PII) |
| `GET /developments/{developmentId}/properties/{unitId}/revisions` | `realestate.property.read` | — | `PropertyUnitRevisionDto[]` |
| `POST /developments/{developmentId}/properties/{unitId}/revisions` | `realestate.property.manage` | `RevisePropertySpecificationRequest` | `PropertyUnitDto` |
| `POST /developments/{developmentId}/properties/{unitId}/verify-authority` | `realestate.authority.verify` | `VerifyPropertyAuthorityRequest` | `PropertyUnitDto` |
| `POST /developments/{developmentId}/properties/{unitId}/release` | `realestate.property.release` | `ChangePropertyReleaseRequest` | `PropertyUnitDto` |
| `GET /developments/{developmentId}/properties/{unitId}/rights` | `realestate.property.read` | — | `PropertyRightDetailDto[]` |
| `POST /property-rights` | `realestate.property.manage` (+ `realestate.authority.verify` if `independenceVerified=true`) | `CreatePropertyRightRequest` | `CreatePropertyRightResult` (`201`) |

### 3.2 R01 — Authoritative Property Availability Search (T02)

- `GET /properties/availability` (`realestate.property.read`)
  - **Query parameters**: `developmentId`, `projectId`, `unitType` (`Apartment|Villa|Commercial|Plot|Building|LandParcel|Other`), `releaseState` (`Unreleased|Released|Withdrawn|Blocked`), `availabilityStatus` (`Unreleased|Available|Held|Reserved|Contracted|Disputed|Withdrawn|Blocked`), `locationId`, `minArea`, `maxArea`, `search` (unitCode ilike, max 120 chars), `sortBy` (`unitCode|area|deliveryDate`), `sortDir` (`asc|desc`), `page` (default `1`), `pageSize` (default `50`, max `200`).
  - **Response**: `PropertyAvailabilityPage { items: PropertyUnitDto[], page, pageSize, hasMore }`.
  - **Server-derived `availabilityStatus`**: Derived from `release_state`, `operational_state`, `active_right_slot`, and `property_claim` (ignoring elapsed unpaid undisputed `TemporaryHold`). Never exposes `customerPartyId`, buyer names, or contract IDs.

### 3.3 R02 — Pricing, Payment Plans & Commercial Offers (T03)

| Method & Path | Permission | Query / Request | Response |
|---|---|---|---|
| `GET /price-lists` | `realestate.pricing.read` | `developmentId`, `state`, `page`, `pageSize` | `PriceListPage` |
| `GET /price-lists/{priceListId}` | `realestate.pricing.read` | — | `PriceListDto` |
| `POST /price-lists` | `realestate.pricing.manage` | `CreatePriceListRequest` | `{ id, state: "Draft" }` (`201`) |
| `POST /price-lists/{priceListId}/revisions` | `realestate.pricing.manage` | `CreatePriceListRevisionRequest` | `PriceListVersionDto` (`201`) |
| `POST /price-lists/{priceListId}/publish` | `realestate.pricing.manage` | — | `{ id, state: "Published" }` |
| `GET /payment-plan-templates` | `realestate.pricing.read` | `developmentId`, `state`, `page`, `pageSize` | `PaymentPlanPage` |
| `GET /payment-plan-templates/{planId}` | `realestate.pricing.read` | — | `PaymentPlanDto` |
| `POST /payment-plan-templates` | `realestate.pricing.manage` | `CreatePaymentPlanRequest` | `{ id, state: "Draft" }` (`201`) |
| `POST /payment-plan-templates/{planId}/revisions` | `realestate.pricing.manage` | `CreatePaymentPlanRevisionRequest` | `PaymentPlanVersionDto` (`201`) |
| `POST /payment-plan-templates/{planId}/publish` | `realestate.pricing.manage` | — | `{ id, state: "Published" }` |
| `POST /offers/preview` | `realestate.pricing.read` (+ `realestate.price.override` if `discountAmount > 0`) | `OfferPreviewRequest` | `OfferPreviewResult` |
| `GET /offers` | `realestate.offer.manage` | `developmentId`, `propertyRightId`, `customerPartyId`, `state`, `page`, `pageSize` | `OfferPage` |
| `POST /offers` | `realestate.offer.manage` (+ `realestate.price.override` if `discountAmount > 0`) | `CreateOfferRequest` | `OfferDto` (`201`) |
| `GET /offers/{offerId}` | `realestate.offer.manage` | — | `OfferDto` |
| `POST /offers/{offerId}/revisions` | `realestate.offer.manage` (+ `realestate.price.override` if `discountAmount > 0`) | `ReviseOfferRequest` | `OfferDto` |
| `POST /offers/{offerId}/issue` | `realestate.offer.manage` | `{}` | `OfferDto` |
| `POST /offers/{offerId}/withdraw` | `realestate.offer.manage` | `WithdrawOfferRequest` | `OfferDto` |

- **Server-calculated fields**: `basePrice`, `negotiatedPrice`, `schedule[].amount`, `schedule[].dueDate` (for `FixedDate` and `ContractDate` + `daysAfterBasis`; `null` for `Handover`/`CustomEvent`), `snapshotFingerprint`, `propertyVersion`, `priceListRevision`, `paymentPlanRevision`.
- **Pricing precedence**: `Unit` (4) > `Location` (3, closest ancestor in `property_location` tree) > `UnitType` (2) > `Development` (1). Ambiguous equal-priority matches fail with `409 realestate.price_rule_ambiguous`.

### 3.4 R03 — Inquiries (EOI), Holds, Reservations & Deposits (T04–T05)

| Method & Path | Permission | Query / Request | Response |
|---|---|---|---|
| `GET /interests` | `realestate.inquiry.manage` | `developmentId`, `customerPartyId`, `state`, `crmLeadId`, `crmOpportunityId`, `page`, `pageSize` | `InquiryPage` |
| `GET /interests/{inquiryId}` | `realestate.inquiry.manage` | — | `InquiryDto` |
| `POST /interests` | `realestate.inquiry.manage` | `CreateInquiryRequest` | `InquiryDto` (`201`) |
| `POST /interests/{inquiryId}/qualify` | `realestate.inquiry.manage` | `QualifyInquiryRequest` | `InquiryDto` |
| `POST /interests/{inquiryId}/close` | `realestate.inquiry.manage` | `CloseInquiryRequest` | `InquiryDto` |
| `POST /holds` | `realestate.reservation.manage` | `CreateHoldRequest` (`holdMinutes`: 5..1440) | `PropertyClaimResult` (`201`/`200` replay) |
| `GET /holds/{claimId}` | `realestate.reservation.manage` | — | `PropertyClaimResult` |
| `POST /holds/{claimId}/confirm` | `realestate.reservation.manage` | `ConfirmHoldRequest` | `PropertyClaimResult` |
| `POST /holds/expire` | `realestate.reservation.manage` | `{}` | `ExpireHoldsResult { expiredCount }` |
| `GET /reservations` | `realestate.reservation.manage` | `developmentId`, `state`, `customerPartyId`, `depositState`, `page`, `pageSize` | `ReservationPage` |
| `POST /reservations` | `realestate.reservation.manage` | `CreateReservationRequest` | `PropertyClaimResult` (`201`/`200` replay) |
| `GET /reservations/{reservationId}` | `realestate.reservation.manage` | — | `ReservationDetailDto` |
| `POST /reservations/{reservationId}/deposit` | `realestate.reservation.manage` + `payments.read` | `LinkReservationDepositRequest` | `PropertyClaimResult` |
| `POST /reservations/{reservationId}/cancel` | `realestate.reservation.manage` | `ReleasePropertyClaimRequest` | `ReservationDetailDto` |
| `POST /reservations/{reservationId}/dispute` | `realestate.reservation.manage` | `DisputeReservationRequest` | `ReservationDetailDto` |
| `POST /claims` | `realestate.reservation.manage` | `AcquirePropertyClaimRequest` | `PropertyClaimResult` |
| `POST /claims/{claimId}/release` | `realestate.reservation.manage` | `ReleasePropertyClaimRequest` | `PropertyClaimResult` |

### 3.5 R04 — Sales Contract Registration (T06)

| Method & Path | Permission | Query / Request | Response |
|---|---|---|---|
| `GET /contracts` | `realestate.contract.read` | `developmentId`, `state`, `legalEffectState`, `financeEffectState`, `propertyRightId`, `page`, `pageSize` | `SaleContractPage` |
| `POST /contracts` | `realestate.contract.manage` | `CreateSaleContractRequest` | `SaleContractDto` (`201` Recorded, `202` Disputed) |
| `GET /contracts/{contractId}` | `realestate.contract.read` | — | `SaleContractDto` |
| `GET /contracts/{contractId}/installments` | `realestate.contract.read` | — | `ContractInstallmentsDto` |

---

## 4. Reference & Lookup Endpoints (Owner Modules)

Do not duplicate master data in Real Estate:
- **Projects**: `GET /api/v1/projects`
- **Directory (Seller & Buyer Parties)**: `GET /api/v1/directory/parties`
- **CRM (Leads & Opportunities)**: `GET /api/v1/crm/leads`, `GET /api/v1/crm/opportunities`
- **Payments (Completed Deposit Receipts)**: `GET /api/v1/payments/legal-entities/{entityId}?direction=Incoming&state=Completed`

---

## 5. Status Values, Transitions & Specialist Gates

- **Development `authorityState`**: `Unverified` → `EvidenceRecorded` → `Verified` (or `Rejected`).
- **Property `releaseState`**: `Unreleased` → `Released` ↔ `Withdrawn` / `Blocked` (Blocked/Withdrawn forbidden while an active claim occupies any atom).
- **Offer `state`**: `Draft` → `Issued` → `Withdrawn` / `Expired` / `Accepted` (revisions return to `Draft` with incremented `revision`).
- **Inquiry `state`**: `Open` → `Qualified` → `Closed`; competing attribution creates `Disputed`.
- **Reservation `state`**: `Reserved` → `Converted` | `Released` | `Disputed` | `Expired`. Paid (`depositPaymentId != null`) and `Disputed` reservations cannot be cancelled/released via normal release.
- **SaleContract orthogonal states**:
  - `state`: `Recorded` | `Disputed` | `Terminated` | `Superseded`
  - `legalEffectState`: `PendingReview` (when clean) | `Blocked` (when conflicting/unverified authority). **Specialist gate**: `Effective` is not auto-activated.
  - `financeEffectState`: `NotRequested` (**Specialist gate**: Invoicing/GL/cash effects remain gated).
  - `possessionState`: `NotDelivered`

---

## 6. Key Error Codes (`ProblemDetails.extensions.code`)

- `400`: `realestate.idempotency_key_required`, `realestate.code_invalid`, `realestate.display_name_invalid`, `realestate.property_type_invalid`, `realestate.property_area_invalid`, `realestate.discount_exceeds_price`, `realestate.contract_ownership_shares_invalid`, `realestate.contract_schedule_total_mismatch`, `realestate.customer_party_unavailable`, `realestate.crm_reference_ambiguous`
- `403`: `realestate.module_unavailable`
- `404`: `realestate.development_not_found`, `realestate.property_not_found`, `realestate.property_right_not_found`, `realestate.price_list_not_found`, `realestate.payment_plan_not_found`, `realestate.offer_not_found`, `realestate.inquiry_not_found`, `realestate.reservation_not_found`, `realestate.sale_contract_not_found`, `realestate.crm_reference_unavailable`
- `409`: `realestate.idempotency_conflict`, `realestate.stale_version`, `realestate.development_code_conflict`, `realestate.property_code_conflict`, `realestate.seller_authority_unverified`, `realestate.property_right_unverified`, `realestate.property_has_active_claim`, `realestate.property_unavailable`, `realestate.property_not_released`, `realestate.price_rule_ambiguous`, `realestate.offer_preview_stale`, `realestate.paid_reservation_not_releasable`, `realestate.claim_release_requires_resolution`, `realestate.deposit_already_linked`, `realestate.deposit_party_mismatch`, `realestate.hold_expired`, `realestate.contract_number_or_reservation_conflict`

---

## 7. Request & Response Examples

### Offer Preview (`POST /offers/preview`)
```json
{
  "propertyRightId": "019b...",
  "priceListVersionId": "019b...",
  "paymentPlanVersionId": "019b...",
  "customerPartyId": "1379eb43-eb26-0d5c-aad2-0ccb5dca4654",
  "priceDate": "2026-12-15",
  "validUntil": "2026-12-30",
  "discountAmount": 50000,
  "discountReason": "Early bird discount"
}
```
Response (`200 OK`):
```json
{
  "propertyRightId": "019b...",
  "propertyUnitId": "019b...",
  "unitCode": "U-T03",
  "basePrice": 1200000,
  "discountAmount": 50000,
  "negotiatedPrice": 1150000,
  "currencyCode": "EGP",
  "snapshotFingerprint": "a1b2c3...",
  "schedule": [
    { "sequence": 1, "componentCode": "DOWNPAYMENT", "allocationKind": "Percentage", "amount": 230000, "currencyCode": "EGP", "dueDate": "2026-12-15", "dueDateBasis": "ContractDate" },
    { "sequence": 2, "componentCode": "INSTALLMENT", "allocationKind": "FixedAmount", "amount": 100000, "currencyCode": "EGP", "dueDate": "2027-01-15", "dueDateBasis": "FixedDate" },
    { "sequence": 3, "componentCode": "HANDOVER", "allocationKind": "Residual", "amount": 820000, "currencyCode": "EGP", "dueDate": null, "dueDateBasis": "Handover" }
  ]
}
```

---

## 8. Development Seed Data

- **Tenant**: `شركة أطلس للتجارة` (`atlas.com`, `admin@atlas.com`) has `real-estate-development` entitled and `Active`. `delta.com` does NOT have `real-estate-development` enabled (isolation verified).
- **Seeded Development**: `DEV-ATLAS-01` (`مشروع تطوير تجريبي - الصلاحية قيد التحقق`, `authorityState: "Unverified"`) with Parcel `P-01` → Phase `PH-01` → Building `B-01` → Floor `F-01` and unreleased unit `APT-001` (`UNIT-SEED-001`).

## R05–R06 collection and amendment routes

Use the Real Estate base prefix in §1. The Development API publishes `GET /openapi/v1.json`. The integration check `CollectionRoutesHaveOpenApiContractsAndRequireAuthentication` checks the live document for the collection and amendment routes and checks anonymous denial on the worklist. Route presence alone cannot establish authority, settlement or source coverage. The API returns ISO calendar dates, UUIDs and camelCase fields. Keep money in exact decimal form, grouped by currency. Never derive a transaction amount from rounded display text.

**Permission combinations** apply within the current tenant and legal entity. Financial reads below mean all three of `subledger.read`, `payments.read` and `invoicing.customer_invoice.read`. The collection service also checks access to the Real Estate, Payments, Subledger and Invoicing modules.

| Operation | Required in addition to financial reads |
| --- | --- |
| Read issued items | `realestate.contract.read` |
| Link an issued item or apply a receipt | `realestate.contract.manage`, `subledger.application.create` |
| Collections, customer sources, amendment history, amendment reconciliation, refund position | `realestate.contract.read`, `subledger.statement.read` |
| Preview an amendment | `realestate.contract.manage`, `subledger.statement.read` |
| Record an amendment | `realestate.contract.manage`, `subledger.statement.read`, `realestate.authority.verify` |

Schedule event recording has its own permission pair below. Permissions let a user record evidence within scope. They do not substitute for legal or accounting authorization.

### Signed schedule maturity (R05 prerequisite)

For POST /contracts (realestate.contract.manage), supply a date only for FixedDate. In the returned contract and GET /contracts/{contractId}, schedule[].dueDate for ContractDate is the recorded signedOn date plus optional daysAfterBasis (0–36500 calendar days). GET /contracts/{contractId}/installments returns the same calculation in installments[].dueDate. Both reads require realestate.contract.read. Signing on 2026-12-29 yields 2026-12-29 for a down payment with no offset and 2027-01-03 with five days. FixedDate retains its original date. EventTriggered remains null without qualifying evidence. Do not derive delinquency from null or infer collection authority, legal effect or outstanding debt from these dates.

RecurringCalendar requires one signed row per occurrence with calendar.monthsFromSignature (0–1200) and calendar.rollRule. MonthEnd selects the final day of the target Gregorian month. SameDayOrLast selects the signature day capped at that month's last day. Each calculation starts at signedOn. No weekend or holiday adjustment is implied. Incompatible basis, calendar and offset combinations return realestate.contract_schedule_due_date_invalid. Offer projections based on priceDate cannot establish signed terms. Reading leaves the stored revision unchanged.

### RE-UX06 issued items and receipt applications

#### Reserving an existing receipt before issuance

Use GET `/contracts/{contractId}/credit-reservations` with the same access as issued obligations. Each CreditHoldStatus contains hold, state and applicationBatchId. POST `/credit-reservations/reserve` or `/credit-reservations/release` with the same permissions as receipt applications. Both accept CreditHold. Generate a stable id for each reservation and use a distinct Idempotency-Key for each action. Keep the body unchanged on release.

```json
{
  "id": "99e99583-aafa-4f9a-afbf-dfc4b23414ec",
  "contractId": "20000000-0000-4000-8000-000000000002",
  "revision": 1,
  "sequence": 2,
  "paymentId": "90000000-0000-4000-8000-000000000001",
  "amount": 50000
}
```

These are illustrative IDs. Pick an unissued schedule line and a completed same-party and same-currency receipt. The customer source shows remaining credit, reserved and available. Available is remaining less reserved. Null means unusable. An earmark moves no cash and creates no debt. Active reservations prevent rescheduling. After linking the issued item, POST `/receipt-applications` with reservationId equal to the hold id and exactly one matching line for the full reserved amount. Subledger consumes it in the application transaction. A reversed application restores ordinary credit. It does not reactivate the reservation. Use GET after a lost response to distinguish Reserved, Released and Consumed. A consumed reservation links to its original application batch.

A reserved credit cannot fund an unrelated application (payments.credit_reserved). A consumed, released or mismatched hold returns payments.reservation_conflict. Treat realestate.reservation_invalid as invalid input. On 409 realestate.reservation_target_invalid or realestate.credit_reservation_conflict refresh the schedule and reservations before retry. Do not silently substitute an ordinary application. The imported Development contract does not supply a completed receipt. Create one through Payments before testing this flow.

Under the entity route, POST /issued-obligations accepts IssuedObligation (contractId, revision, sequence, invoiceId, openItemId, buyerId, evidence). This is a factual match to a pre-existing invoice debit. The amount, party, date, currency, entity, active revision and invoice identity must match. A pending specialist decision stays pending. The operation cannot issue a legal receivable or reserve future credit.

POST /receipt-applications accepts ApplyInstallmentReceipt (paymentId, applicationDate, settlementDate, lines of contractId, revision, sequence, amount). Supply 1–50 distinct mapped targets for one buyer and currency. Use Payments incoming and complete commands once for cash or bank transfers. Reuse an existing completed receipt, including a converted reservation deposit. Keep the same Idempotency-Key and body on timeout. The owner returns batchId, applicationIds and alreadyApplied. A changed payload conflicts. Retry only the allocation when the receipt exists. An unallocated balance stays with the payment.

GET /contracts/{contractId}/issued-obligations returns the mapped subset in sequence order, bounded by the signed schedule. Empty does not imply zero due. Each CollectionPosition includes original, settled, outstanding, currency, dueDate, scheduleReference, ownerVersion and application history. Deduplicate creditRemaining by creditItemId. ReversedOn records a correction. Use the owner's current outstanding amount. A reversed application does not imply a cash reversal.

Use current revision and sequence from the mapped position, including for untouched items carried forward after rescheduling. A reservation deposit can be reused only for its converted contract and verified deposit state. Do not spread that deposit across unrelated contracts. For a normal receipt split across contracts, show every application against its own open item and display the remaining payment credit once. A partially successful network journey can leave a completed payment without an application. Recover the existing payment first.

### RE-UX07a registration and RE-UX07b custody and outcomes

POST `/api/v1/payments/legal-entities/{entityId}/instruments/batches/incoming` requires payments.incoming.create. Use the sibling `/outgoing` with payments.outgoing.create for paper issued to a counterparty. Both take InstrumentBatch with a stable batchId and 1–100 rows. Each row contains a distinct rowId and command (InstrumentCommand). Use Received for incoming or Issued with face.outgoing true for outgoing. Supply version zero, actual custody, event date and evidence. Outgoing paper cannot cover a customer receivable. It is excluded from collection views. The original seriesId is face.instrumentId. Use that ID for later events. For outgoing series retain payments.outgoing.create in addition to the action permissions below.

Each accepted row commits independently with the key derived from batchId and rowId. InstrumentBatchResult returns accepted, rejected, unknown, remaining and rows with rowId, status, errorCode and recorded. Keep the original identifiers for retries and corrected rejected rows. Recover Unknown with the identical command before continuing the remaining rows. Reuse of an accepted key for a different command conflicts. Duplicate row IDs reject the envelope with payments.instrument_batch_invalid. Wrong direction or event rejects that row with payments.instrument_row_invalid. A second live allocation exceeding uncovered outstanding returns payments.instrument_allocation_invalid. An issued cheque is evidence of paper only. It creates no outgoing payment.

For registration, each cheque has its own series, first face and operation key. The single-series endpoint commits one event at a time. Keep per-row results for a multi-cheque entry, recover each ambiguous response using its original key and never resubmit confirmed rows under new identities. A group of successful rows does not imply that every row succeeded.

Start with `expectedVersion: 0` and use the last committed `version` for each subsequent event. Supply a distinct 1–180 character key per event. Dates must be nondecreasing. Both custodian and evidenceReference are required and limited to 200 characters each. Transferred requires a different custodian. Supply no face for a transfer, presentation, return, cancellation or reported clearance. A future-dated receipt stays PendingMaturity in history until another event. Maturity alone does not change custody or create cash.

Optional face.allocations requires subledger.statement.read. Supply 1–100 distinct openItemId and amount pairs from issued obligations for the same buyer and currency. Their sum cannot exceed the cheque amount. Repeat the intended allocations on replacement. Omitting allocations leaves the new face unassigned. Each verified statement installment exposes instruments with seriesId, instrumentId, maturity, state, faceAllocation and activeCoverage. Returned and cancelled paper retains its face allocation with zero active coverage. Coverage describes paper only. Several instruments can refer to the same obligation, and subsequent settlements can leave coverage above outstanding. Never subtract it from outstanding or add it to receipts.

Payments owns GET and POST /api/v1/payments/legal-entities/{entityId}/instruments/{seriesId}/events. GET requires payments.read and returns up to 100 events in version order after the optional afterVersion cursor. POST accepts InstrumentCommand (eventType, expectedVersion, occurredOn, custodian, evidenceReference, face) and Idempotency-Key. Use a stable seriesId matching the first instrumentId. Face is required for Received, Issued and Replaced only, with instrumentId, partyId, beneficiary, bank, numberLastFour, maturity, amount and currency. Send only the four-digit suffix. Never include an account number or scan in free text.

Received may be PendingMaturity. Transferred records custody. Presented requires maturity. Returned permits replacement by a distinct instrument for the same party, beneficiary, amount and currency. Replaced retains the prior identity. Cancelled ends an eligible series. Commands use payments.incoming.create, with payments.cancel_pending for replacement or cancellation and payments.provider.reconcile for reported outcomes. Refresh history after a 409 version or key conflict.

Outgoing clearance matching requires a Payment debit and outgoing return matching requires a ReturnedCheque credit. Outgoing financial recognition remains restricted under RE-F2.

**Bank evidence workflow**

1. For Presented, supply the optional **treasuryAccountId** on InstrumentCommand to permit later matching. Select the actual Banking account using `GET /api/v1/banking/treasury-accounts?legalEntityId={entityId}` with `banking.accounts.read`. Use the actual presentation reference in evidenceReference. Keep the Banking account identity distinct from a Payments paymentAccountId.
2. With `banking.statements.read`, use Banking GET `/treasury-accounts/{accountId}/statements`, `/statements/{statementId}/lines` and `/statement-lines/{lineId}` under `/api/v1/banking`, each with legalEntityId. Attach **statementLineId** to ClearanceReported or Returned. The line must be eligible and unused, on a validated statement for the presenting account. The reference, amount and currency must match the presentation and cheque. The booking date must be between presentation and outcome, no later than today.
3. ClearanceReported without a line enters AwaitingBankVerification. For incoming paper, a matching Receipt credit from Presented or AwaitingBankVerification yields ClearanceEvidenceMatched. Returned can record the factual return from Presented or AwaitingBankVerification. A ReturnedCheque debit can evidence that return, including a subsequent evidence event for an unevidenced return. After ClearanceEvidenceMatched the debit is required and cannot predate the matched credit. Returned, Cancelled and ClearanceEvidenceMatched have zero active paper coverage. **FinancialEffect remains Restricted.** No bank match here posts a payment or discharges a debt.
4. Recheck the recorded version using `GET /instruments/{seriesId}/events/{version}/bank-evidence` under Payments with `payments.read`, `banking.statements.read` and available Banking access. InstrumentEvidenceReconciliation compares recorded and current evidence, including statement and line versions. Verified means an exact match. ReconciliationRequired means a changed or unavailable source. A version without attached bank evidence returns 404. History can omit treasuryAccountId and bankEvidence when Banking access is unavailable. Never treat redaction as evidence that a cheque was not cleared.

### RE-UX08 collection worklist and RE-UX16 contract statement

Optional filters are propertyRightId, search (literal contract number or unit code substring, maximum 150 characters), component (exact component code), dueFrom and dueTo (inclusive) and maturity (one of the six values below). A reversed range or unknown state returns realestate.collection_filter_invalid. UnitCode, propertyRightId and buyers accompany each item. Resolve buyer labels through the authorized Directory lookup. A dated range excludes unresolved conditional rows. Date and maturity filters apply after owner reconciliation to a bounded source page. Continue while hasMore even when a page contains no matches. The receipts array covers only returned verified rows.

For the worklist omit contractId. For a statement filter on contractId and use buyerId to narrow the contract set if necessary. Both routes return the same `CollectionStatement` shape. Keep `items[].contractAmount`, `source.settled`, `outstanding`, paper coverage and party-level unallocated credit in separate columns or totals. Deduplicate across pages by contract, revision and sequence for rows, payment ID for receipts and application ID for applications. Refresh all affected pages after a change. Do not apportion one receipt's full value to each contract.

Page coverage is `NoData`, `Incomplete` or `VerifiedPage`. Row coverage is `Unlinked` when no issued mapping exists, `Unavailable` when the referenced owner evidence fails verification, or `Verified` when it matches. An empty or incomplete page cannot support a definitive customer total. Treat `outstanding: null` as unknown. Aging a conditional row against a later date never supplies its missing event.

GET /collections?agingDate=2026-12-29 supports optional buyerId and contractId. Page and pageSize default to 1 and 50 with 100 rows maximum. The page is ordered by signature descending, contract ID, then signed row order. AgingDate classifies maturity against current owner balances and does not reconstruct a historical statement. The report covers recorded non-blocked sales only. Joint buyers share the same contractual row. Never sum several buyer views to get portfolio totals.

StatementInstallment retains the contracted amount separately from nullable outstanding, a linked CollectionPosition, and Conditional, Future, Due, Overdue, Settled or PastDateUnverified maturity. A missing link cannot establish a zero or prove overdue debt. VerifiedPage covers only the returned page. Check hasMore. Receipts are deduplicated by payment ID. Use Payments state for reversal status. Application creditRemaining is the raw open-item amount and is not sufficient for a new allocation.

GET /collections/customers/{buyerId}/sources uses the same page bounds with independent moreCredits and moreInstruments flags. CreditPosition carries remaining only for matched completed cash or bank-transfer sources. Legacy sourceReference without a Payments identity is Unverified. Do not treat a reversed receipt's open credit as spendable. Instruments describe the party's paper, including previouslyReturned, without implying coverage of a particular contract. Both routes also require subledger.statement.read.

POST /contracts/{contractId}/schedule-events records authorized evidence for a matching signed EventTriggered triggerReference. Requires realestate.contract.manage, realestate.authority.verify and Idempotency-Key. Send revision, sequence, occurrenceDate, triggerReference and evidenceReference. Use the current revision and an actual occurrence between signedOn and today's UTC date inclusive. An unrelated reference returns realestate.trigger_mismatch. A different occurrence for the same signed row conflicts. No automatic event is inferred from age or planned handover. A legacy row without a named trigger stays conditional.

### RE-UX09a rescheduling and RE-UX09b early settlement

For an EarlySettlement concession set concessionComponent to a current component code. The server can resolve a single component automatically. It rejects unknown codes, ambiguous concessions, amounts above that component's remaining value and precision beyond the owner scale. Display impact.settlementComponents with scheduled, applied, issuedOpen, proposedConcession and proposedRemaining per component. This proposal leaves issued amounts unchanged. Obtain a fresh preview if the buyer pays while a proposal is under review.

All amendment kinds use the same preview and record routes, including RE-UX10 and RE-UX11a/b. The contract must be Recorded, its legal effect neither Blocked nor Rejected, and expectedRevision current. Use an effectiveOn between the signature date and today's UTC date inclusive, a 3–500 character reason, authorityReference up to 200 characters and evidenceReference up to 500. Omit fields belonging to other kinds. Amount precision comes from FinanceBase on effectiveOn.

Display the server's `before`, `proposed`, `issued`, `buyers`, `originalRightId`, `resultRevision`, `currency` and monetary summary before recording. Send the normalized preview terms and opaque token together as `{ "terms": { … }, "previewToken": "…" }`. Never hash or recalculate a preview client-side. Store the returned `AmendmentRecord.id` for dependent actions. History pages start at 1 and stop at 10000, in groups of 20.

For Reschedule, select 1–200 distinct current sequences. Each replacement is a `ContractScheduleInput` with a unique sequence above the old maximum, positive amount, original currencyCode, original componentCode, dueDateBasis `FixedDate` and a future dueDate. Preserve the sum per component and stay within 200 resulting rows. Issued, conditional or already due rows cannot be replaced by a commercial-only revision. Check the returned state for instrument restrictions. After a CommercialRevision refetch the current schedule and mapped rows before allocating. Leave the prior snapshot unchanged.

For EarlySettlement, concession ranges from zero through the positive commercial remainder. The proposal compares the current consideration less confirmed applications against the amount after concession. Even if the proposed remainder is zero, pending review supplies no receipt, credit note, discharge or permission to close the contract.

POST /contracts/{contractId}/amendments/preview accepts AmendmentTerms with kind, expectedRevision, effectiveOn, reason, authorityReference and evidenceReference plus the applicable kind-specific fields. Check `impact` for current contract and possession states, property and financial effects, restriction, hasReservedCredit, instruments, refundSource and attributedReceiptAmount. Historical records may predate impact. Always refresh the preview before a new decision.

POST /contracts/{contractId}/amendments takes terms, previewToken and optional execute with Idempotency-Key. **Recording a CommercialRevision commits the revision even when execute is omitted.** Never use the record endpoint as a dry run. For a restricted or pending action, omit execute to preserve evidence only. Sending `execute: true` on a restricted effect returns 409 with the restriction code. Never downgrade and retry a denied execution automatically as a different command. Retry an ambiguous outcome with the identical payload, key and actor. GET on the same path returns history newest first.

CommercialRevision changes the commercial schedule only. Restricted preserves the original schedule. PendingReview cannot waive debt or imply collection. ConfirmedOpen is issued open only. CommercialRemaining is consideration less confirmed settlements. ProposedRemaining is a scenario, never the owner balance.

For recovery use `GET /contracts/{contractId}/amendments/{reviewId}` to compare `recorded` with currentRevision, contractState, legalEffectState, possessionState, currentRightId, ownerBalancesChanged, currentIssued and optional refund. The reviewState can retain the original state or report Superseded, OwnerBalancesChanged, RightsChanged, TargetUnavailable or BuyerUnavailable. Inspect ownerBalancesChanged independently even if the rights or buyer status takes precedence. Preserve the historical snapshot and obtain a fresh preview for changed intent.

### RE-UX11a buyer assignment and RE-UX11b unit swap

Select an active, visible Directory party outside the current buyer set. Private consideration is optional, nonnegative and separate from consideration owed to the developer. Display proposedBuyerName alongside the original buyers. For a swap, use a different right with positive replacementPrice in contract currency. The server returns priceDifference (replacement less original consideration) and rightsVersion. Treat the version as opaque. Refresh both properties after a conflict and require a new preview. A negative difference cannot authorize an automatic refund.

Use the amendment routes for Assignment with newBuyerId, optional privateConsideration and optional obligationTreatment (`Preserve` or `TransferRequested`), or Swap with targetRightId, replacementPrice and optional proposedCarry. PendingReview preserves all original parties, receipts and claims. TransferRequested records intent only. Private consideration never enters developer cash. Proposed carry defaults to zero and cannot exceed either applied or replacementPrice. The swap proposal's proposedRemaining is replacementPrice less proposedCarry. Swap validates active released rights under the same legal seller and rechecks availability inside the claim lock. A competing claim returns realestate.swap_target_unavailable. No reservation or release is implied by a preview or a recorded proposal. No authorized legal transfer path is active under RE-G02.

### RE-UX10 cancellation and refund

Use one action per request. For a dependent action, use a prior record of the required kind on the same contract and revision, with effectiveOn no earlier than its predecessor. Never substitute the contract ID, deposit ID or preview token for priorActionId. A restricted release leaves the original right claimed. Do not advertise availability based on a pending cancellation.

Record Cancellation through the amendment routes. Termination and Refund require the Cancellation record ID in priorActionId. Release requires the Termination record ID. These are separate evidence records. Restricted never frees a right or creates a payable. Refund takes positive refundRequested and optional refundReceiptId, defaulting to the converted deposit. The receipt must be a completed, unrestricted cash or bank transfer for a buyer and contract currency. The request cannot exceed the attributed deposit or the active applications of that receipt to this contract. Do not add the same deposit and its applications twice.

GET /contracts/{contractId}/amendments/{reviewId}/refund reads a RefundPosition. Independently authorized Payments refunds for that original receipt use the correlation reason RE- followed by the review UUID without hyphens. Use the Payments refund draft and completion APIs with separate stable keys, payments.refund.create and payments.complete_manual. Draft payments are pending, completed outflows are paid. RemainingRequested compares the request with actual payments. It is not authorization to pay or an accounting liability. An excess needs reconciliation.

Read `GET /{paymentId}/refund-eligibility` under Payments with `payments.read` before an independently authorized payout. `PaymentRefundEligibilityView` reports originalAmount, alreadyRequestedOrRefundedAmount, remainingRefundableAmount and eligible for the receipt as a whole. Compare with the review's requested, paid, pending, remainingRequested and payments. A pending outflow still counts against capacity. RemainingRequested is the nonnegative difference between requested and paid, including amounts still pending. Never initiate another payout for an unresolved pending amount.

The review states are Requested, PaymentPending, PartiallyPaid, Paid and ReconciliationRequired. Use uncommittedRequest for the request portion remaining after both paid and pending amounts, floored at zero. For the acceptance case the original deposit is EGP 20,000, the request is 18,000 and one completed 10,000 refund leaves 8,000 requested but unpaid. The 2,000 difference is no evidence of a fee. Re-read both owner eligibility and the review after completion or reversal. Stop payout on unverified amounts, a mismatched currency, excess payments or incomplete evidence.

### Route and recovery index

The following paths are relative to the Real Estate prefix unless the owner is named. All POST requests require the session CSRF token. The preview has no side effects. Supply a stable Idempotency-Key for writes. Real Estate and single instrument events return HTTP 200. Payments created drafts return 201. A 409 requires checking the original operation and current owner state before changing intent. Do not retry rejected validation as a new cash movement.

| Journey | Method and path | Request → successful result |
| --- | --- | --- |
| RE-UX06 | POST /issued-obligations | IssuedObligation → IssuedObligation |
| RE-UX06 | POST /receipt-applications | ApplyInstallmentReceipt → SubledgerApplicationResult |
| RE-UX06 | POST /credit-reservations/reserve or /credit-reservations/release | CreditHold → CreditHoldStatus |
| RE-UX06, 16 | GET /contracts/{contractId}/credit-reservations | CreditHoldStatus[] |
| RE-UX07a | Payments POST /instruments/batches/incoming or /instruments/batches/outgoing | InstrumentBatch → InstrumentBatchResult |
| RE-UX06, 16 | GET /contracts/{contractId}/issued-obligations | CollectionPosition[] |
| RE-UX07a/b | Payments POST /instruments/{seriesId}/events | InstrumentCommand → InstrumentEvent |
| RE-UX07b | Payments GET /instruments/{seriesId}/events | afterVersion → InstrumentEvent[] |
| RE-UX07b | Payments GET /instruments/{seriesId}/events/{version}/bank-evidence | InstrumentEvidenceReconciliation |
| RE-UX08, 16 | GET /collections | agingDate, contractId?, buyerId?, propertyRightId?, search?, component?, dueFrom?, dueTo?, maturity?, page?, pageSize? → CollectionStatement |
| RE-UX08, 16 | GET /collections/customers/{buyerId}/sources | page?, pageSize? → CustomerCollectionSources |
| RE-UX08 | POST /contracts/{contractId}/schedule-events | ScheduleEvent → ScheduleEvent |
| RE-UX09a–11b | POST /contracts/{contractId}/amendments/preview | AmendmentTerms → AmendmentPreview |
| RE-UX09a–11b | POST /contracts/{contractId}/amendments | RecordAmendment → AmendmentRecord |
| RE-UX09a–11b | GET /contracts/{contractId}/amendments | page? → AmendmentRecord[] |
| RE-UX09a–11b | GET /contracts/{contractId}/amendments/{reviewId} | AmendmentReconciliation |
| RE-UX10 | GET /contracts/{contractId}/amendments/{reviewId}/refund | RefundPosition |

#### Financial sources and owner commands

Payments prefix is `/api/v1/payments/legal-entities/{entityId}`. Keep the same entity on all calls and pass the appropriate branchId when applicable. Use the existing owner selectors. Each draft, completion, allocation, reversal and refund is a separate operation with its own key.

| Owner path | Required permission | Payload or use |
| --- | --- | --- |
| Payments GET /accounts | payments.account.read | Select an eligible account in the active entity and branch. |
| Payments GET /{paymentId} | payments.read | PaymentRecord including id, number, partyId, amount, currencyCode, method, state and version. |
| Payments GET /{paymentId}/refund-eligibility | payments.read | PaymentRefundEligibilityView for the original receipt. |
| Payments POST /incoming | payments.incoming.create | CreatePaymentRequest → 201 PaymentRecord. |
| Payments POST /{paymentId}/complete | payments.complete_manual | No request body. Use the draft ID for a receipt or refund → 200 PaymentRecord. |
| Payments POST /{paymentId}/refunds | payments.refund.create | CreateRefundRequest against the original receipt → 201 PaymentRecord for the refund. |
| Payments POST /{paymentId}/reverse | payments.reverse | ReversePaymentRequest → 200 PaymentRecord. |
| GET /api/v1/invoicing/customer-invoices/{invoiceId}?legalEntityId={entityId} | invoicing.customer_invoice.read | Inspect the invoice behind obligation.invoiceId. |
| GET /api/v1/subledger/open-items/{openItemId}?legalEntityId={entityId} | subledger.read | Inspect the debit or the payment credit by its own ID. |
| POST /api/v1/subledger/applications/{applicationId}/reverse | subledger.application.reverse | ReverseApplicationCommand correcting a specific application. |

For `CreatePaymentRequest`, supply legalEntityId, optional branchId, type `CustomerReceipt`, partyId, amount as a decimal string, currencyCode, method `Cash` or `BankTransfer`, paymentAccountId, paymentDate and postingDate. Optional fields are valueDate, bankReference, customerReference, supplierReference, sourceType and sourceReference. Do not invent an invoice or source to fill optional fields. Cash draft and completion operations also require `payments.cashbox.use`. Wait for Completed before applying. Use the returned id as paymentId. Payment creation and completion are never embedded in a Real Estate form submission.

`CreateRefundRequest` carries paymentAccountId, method, amount as a decimal string, paymentDate, postingDate, optional valueDate, reasonCode and optional bankReference. Use the review correlation described in RE-UX10. Cash refund drafts also require `payments.cashbox.use`. A successful draft response alone proves no payout.

To correct an application, send `ReverseApplicationCommand` with legalEntityId as a value object (`{"value":"<entity UUID>"}`), applicationId, idempotencyKey **in the body**, effectiveDate and reason. The endpoint takes the application identity from the route, actorId from the session and correlationId from request context. Refresh applications and receipt availability after reversal. For an actual cash reversal use `ReversePaymentRequest` with paymentDate, postingDate, reasonCode and applicable feeDispositions (feeId, disposition, optional evidenceReference). Resolve any existing refund or active applications through their owner first.

#### Failure and recovery behavior

Use the response `code` when present, with HTTP status as fallback. Localize the action the user can take. Avoid exposing IDs or raw exception details.

| Result | Recovery |
| --- | --- |
| 400 realestate.idempotency_key_required, realestate.idempotency_key_invalid, payments.idempotency_key_required | Check the operation key. Preserve a previously accepted key. |
| 400 realestate.page_invalid, realestate.aging_date_required, realestate.allocation_invalid | Correct dates, paging or amounts. Pages must be 1–10000. |
| 401 / 403, including realestate.collection_owner_unavailable | Reauthenticate or resolve entity, owner access and permissions before showing protected data. |
| 404 realestate.contract_unavailable, realestate.amendment_missing | Confirm the current scope and refresh the parent record. |
| 409 realestate.trigger_mismatch, realestate.trigger_conflict | Re-read the signed trigger and existing evidence. Never overwrite an occurrence. |
| 409 realestate.issued_item_mismatch, realestate.obligation_link_conflict, realestate.issued_item_required, realestate.receivable_unavailable | Reload invoice, owner item, schedule and existing links. Leave unknown balances unverified. |
| 409 payments.application_over_available, payments.application_over_target, payments.application_balance_changed | Re-read unallocated credit and target balances before proposing a new allocation. |
| 409 realestate.idempotency_conflict, payments.idempotency_conflict, payments.instrument_conflict | Reconcile the original operation first. Refresh instrument version and custody before a new action. |
| 422 payments.instrument_transition_invalid, payments.instrument_allocation_invalid, payments.instrument_amount_invalid | Correct state, dates or face allocations. Never report clearance from a validation failure. |
| 422 payments.instrument_account_invalid, payments.instrument_bank_evidence_invalid | Check the presenting account, original bank reference and current eligible statement line. Never substitute a free-text clearance claim. |
| 422 realestate.amendment_invalid, 409 realestate.amendment_stale, realestate.action_already_recorded, realestate.swap_target_unavailable | Review history, current revision, rights and owner evidence. Correct the terms or preview again. |
| 409 realestate.amendment_rows_protected, realestate.settlement_authority_required, realestate.assignment_restricted, realestate.swap_restricted, realestate.cancellation_restricted, realestate.termination_restricted, realestate.release_restricted, realestate.refund_authority_required | Execution denied. Display the preview restriction and keep protected effects unavailable. |
| 409 realestate.refund_source_unavailable, realestate.refund_evidence_incomplete, payments.refund_exceeds_refundable_amount, payments.reversal_has_applications, payments.reversal_refund_exists | Reconcile receipt, applications and outstanding refund requests with the respective owner. |

### Example interaction from authenticated acceptance

Use IDs returned by the preceding owner calls. The UUIDs below illustrate their positions. This request allocates one completed EGP 100,000 receipt.

```json
{
  "paymentId": "10000000-0000-4000-8000-000000000001",
  "applicationDate": "2026-12-29",
  "settlementDate": "2026-12-29",
  "lines": [
    { "contractId": "20000000-0000-4000-8000-000000000001", "revision": 1, "sequence": 1, "amount": 30000 },
    { "contractId": "20000000-0000-4000-8000-000000000002", "revision": 1, "sequence": 1, "amount": 60000 }
  ]
}
```

The response identifies one batch and two application IDs. On replay alreadyApplied is true. The credit remains 10,000 once. Unlinked obligations cannot consume that credit through the application endpoint.

**Development Seed** provides Atlas agreement `NILE-2026-302` for أحمد محمود عبدالسلام, an imported EGP 1,200,000 agreement pending reconciliation. On 2026-12-29 revision 1 has a 240,000 signature installment due that day, an 80,000 fixed installment due 2027-01-31 and an 880,000 conditional installment waiting for `CERT-302`. Check Due, Future and Conditional at that aging date. Before mapping expect unknown outstanding and Incomplete page coverage. Do not invent a certificate or payment to populate the statement. The split receipt, refund and early settlement examples use separate authenticated acceptance fixtures.

For a settlement preview send the following terms. Recording uses the exact same terms object and the returned previewToken.

```json
{
  "kind": "EarlySettlement",
  "expectedRevision": 2,
  "effectiveOn": "2026-12-29",
  "reason": "Review settlement offer",
  "authorityReference": "Review-02",
  "evidenceReference": "Offer-02",
  "concession": 20000
}
```

On the verified 1,200,000 schedule, applied is 290,000, commercialRemaining is 910,000, confirmedOpen is 30,000 and proposedRemaining is 890,000. An imported schedule with incomplete linkage has no verified customer balance. Never treat commercialRemaining as an issued receivable or use it for automatic collection notices.


---

## R07–R08: Commissions, Attribution, Development Cost Management & Cash Forecasting

Base route prefix for all endpoints below:
`/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}`

### Permissions

- `realestate.commission.read`: read commission agreements, contract attributions, and commission entitlements/events.
- `realestate.commission.manage`: create/version commission agreements, record contract attributions/disputes, calculate/progress/settle/clawback/recover commissions.
- `realestate.cost.read`: read cost pools, source attributions, allocation runs, assigned collection rights, development cost summaries, unit operational profitability, and cash forecasts.
- `realestate.cost.manage`: create cost pools, attribute project source facts, create/release assigned collection rights.
- `realestate.cost.allocate`: preview and commit cost allocation runs (including signed delta correction runs).

### RE-UX12 — Broker Attribution & Commissions

| Method | Path | Permission | Idempotency-Key | Purpose |
|---|---|---|---|---|
| GET | `/commissions/agreements` | `realestate.commission.read` | No | List versioned commission agreements |
| GET | `/commissions/agreements/{agreementId:guid}` | `realestate.commission.read` | No | Get agreement with all immutable versions |
| POST | `/commissions/agreements` | `realestate.commission.manage` | No | Create agreement + v1 (`ExternalBroker`, `Agency`, `InternalSalesperson`) |
| POST | `/commissions/agreements/{agreementId:guid}/versions` | `realestate.commission.manage` | No | Append immutable version (`expectedVersion` optimistic lock) |
| GET | `/contracts/{contractId:guid}/attributions` | `realestate.commission.read` | No | List active, disputed, and superseded attributions |
| POST | `/contracts/{contractId:guid}/attributions` | `realestate.commission.manage` | No | Record `Direct`, `ExternalBroker`, or `Shared` attribution (`markDisputed` preserves dispute history) |
| GET | `/commissions/entitlements?contractId={id}` | `realestate.commission.read` | No | List entitlements and immutable event history |
| GET | `/commissions/entitlements/{entitlementId:guid}` | `realestate.commission.read` | No | Get single entitlement + events |
| POST | `/contracts/{contractId:guid}/commissions/calculate` | `realestate.commission.manage` | Required | Idempotent server-authoritative calculation from active attribution + contract schedule |
| POST | `/commissions/entitlements/{entitlementId:guid}/progress` | `realestate.commission.manage` | Required | Re-evaluate verified owner collections / milestone trigger |
| POST | `/commissions/entitlements/{entitlementId:guid}/request-settlement` | `realestate.commission.manage` | Required | Create AP payable draft via `invoicing` (external) or `hr-payroll` intent (internal); preserves `RE-G05` |
| POST | `/commissions/entitlements/{entitlementId:guid}/confirm-payment` | `realestate.commission.manage` | Required | `ConfirmCommissionPaymentRequest(paymentId,evidenceReference)` verifies completed outgoing Payments owner fact, beneficiary, currency and payable headroom before increasing `paidAmount` |
| POST | `/commissions/entitlements/{entitlementId:guid}/clawback` | `realestate.commission.manage` | Required | Record recoverable clawback without erasing historical paid/earned amounts |
| POST | `/commissions/entitlements/{entitlementId:guid}/recover` | `realestate.commission.manage` | Required | `RecordCommissionRecoveryRequest(recoveredAmount,ownerReceiptId,evidenceReference)` requires a completed matching Payments receipt; claim and actual recovery remain distinct |

**State Machine (`StageCode`)**:
`Estimated` → `Calculated` → `EligibleEarned` → `ApprovedPayable` → `Paid` / `Recovered`
- `Signing` trigger earns `signingSharePercent` (default 100%) immediately on calculation.
- `CollectionThreshold` trigger earns only when verified owner receipts on non-excluded schedule components reach `collectionThresholdPercent` of `commissionBaseAmount`.
- `SigningAndCollectionThreshold` earns `signingSharePercent` at effective signature and the remaining amount only after verified eligible collections reach the threshold. The canonical 24,000 EGP example yields 12,000 at signing, then the remaining 12,000 after 360,000 collected; the 60/40 beneficiaries receive 7,200/4,800 first and 14,400/9,600 in total.
- `Milestone` trigger remains `Calculated` until progressed with milestone evidence.
- **Preserved Specialist Gate (`RE-G05`)**: `request-settlement` creates an `Invoicing` Payable **Draft** (`ownerSettlementModule = "invoicing"`) or records a `hr-payroll` intent; it never posts AP, executes payroll, or disburses cash.

**Key Error Codes**:
`409 realestate.commission_agreement_conflict`, `409 realestate.concurrency_conflict`, `409 realestate.broker_party_inactive`, `409 realestate.salesperson_not_in_entity`, `409 realestate.attribution_required`, `409 realestate.commission_not_eligible`, `409 realestate.commission_clawback_invalid`, `409 realestate.commission_recovery_invalid`, `409 realestate.commission_payment_mismatch`, `409 realestate.commission_payment_already_used`, `409 realestate.owner_receipt_required`, `409 realestate.owner_receipt_mismatch`, `409 realestate.owner_receipt_already_used`.

### RE-UX13a / RE-UX13b / RE-UX13c — Development Cost Management, Allocation & Cash Forecasting

| Method | Path | Permission | Idempotency-Key | Purpose |
|---|---|---|---|---|
| GET | `/costs/pools?developmentId={id}` | `realestate.cost.read` | No | List cost pools |
| POST | `/costs/pools` | `realestate.cost.manage` | No | Create cost pool (`Development`, `Location`, `Unit`; `Direct`, `MeasuredArea`, `PlannedArea`, `EqualCount`, `RelativeValue`) |
| GET | `/costs/attributions?developmentId={id}&poolId={id}` | `realestate.cost.read` | No | List active and reversed source attributions |
| POST | `/costs/attributions` | `realestate.cost.manage` | Required | Attribute real `Projects` source fact (`sourceFactId`), enforcing zero over-allocation and optional `correctionOfId` reversal |
| POST | `/allocations/preview` | `realestate.cost.allocate` | No | Preview deterministic unit allocation + `FinanceBase` rounding + residual conservation |
| POST | `/allocations/commit` | `realestate.cost.allocate` | Required | Commit immutable `cost_allocation_run` + `cost_allocation_line` (supports `priorRunId` signed delta correction) |
| GET | `/allocations/runs?developmentId={id}&poolId={id}` | `realestate.cost.read` | No | List committed allocation runs |
| GET | `/allocations/runs/{runId:guid}` | `realestate.cost.read` | No | Get single allocation run + lines |
| GET | `/assigned-rights?developmentId={id}&contractId={id}` | `realestate.cost.read` | No | List assigned collection rights |
| POST | `/assigned-rights` | `realestate.cost.manage` | No | Record assigned collection right (escrow/lender/beneficiary restriction) |
| POST | `/assigned-rights/{rightId:guid}/release?expectedVersion={v}` | `realestate.cost.manage` | No | Release assigned collection right with optimistic concurrency |
| GET | `/developments/{developmentId:guid}/cost-summary?currencyCode={cur}` | `realestate.cost.read` | No | Reconcile `Projects` actuals/commitments/ETC with direct & shared allocations (`ConstructionActive` optional) |
| GET | `/developments/{developmentId:guid}/unit-profitability?currencyCode={cur}` | `realestate.cost.read` | No | Operational unit cost & estimated margin (`isOperationalEstimate: true`, `recognizedAccountingProfitAvailable: false`) |
| GET | `/developments/{developmentId:guid}/cash-forecast?asOfDate={d}&horizonEndDate={d}&currencyCode={cur}` | `realestate.cost.read` | No | Expected collections, conditional obligations, assigned rights outflow, commitments, and funding gap |

Banking exposes `GET /api/v1/banking/cash-forecast/owner-sources?legalEntityId={id}&asOfDate={d}&horizonEndDate={d}` under `banking.cash_forecast.read`. Each typed source line carries module, document, owner open item, version, due date, direction, amount, currency and coverage. Real Estate supplies issued, verified outstanding receivables only. Assigned rights mark coverage as `AssignedRightRestricted`; conditional and unissued installments do not become forecast cash. Planning consumes the same owner source through `IPlanningOwnerReconciliationSource`. Both readers traverse all contract and statement pages and deduplicate owner identities.

**Preserved Specialist Gates (`RE-G03`, `RE-G04`, `RE-G06`)**:
- Operational unit margin and development cost summaries are **operational estimates only** (`recognizedAccountingProfitAvailable: false`); they never represent statutory WIP, COGS, or recognized accounting profit.
- `Construction` activation is optional (`constructionActive: false` when not enabled).
- **Development Seed Fixtures**:
  - `BRK-ATLAS-01`: External broker agreement on `DEV-ATLAS-01` (2%, `CollectionThreshold` 20%, excludes `MaintenanceDeposit`, clawback enabled).
  - `POOL-ATLAS-INFRA`: Development-level cost pool (`MeasuredArea`, `EGP`) on `DEV-ATLAS-01`.
  - `AUTH-RIGHT-SEED-01`: Active assigned collection right (`100,000 EGP`) on `DEV-ATLAS-02` / `NILE-2026-302`.

### RE-UX14 / RE-UX15 — Handover evidence and linked defects

The backend supports factual appointment and possession events. `readinessCoverage=ProjectStateOnly` and `clearanceCoverage=EvidenceOnly` explicitly prevent specialist certification from being inferred from project state or a recorded clearance reference. Document integrity is distinct from readiness certification, detailed measurements and legal clearance. Frontend must show these as pending rather than infer them from event existence.

| Method | Path | Permission | Idempotency-Key | Current effect |
|---|---|---|---|---|
| GET | `/contracts/{contractId}/handover` | `realestate.contract.read` plus financial read access | No | `HandoverPosition` with possession, appointment, clearance, issued owner outstanding, unissued matured/future/conditional schedule amounts, coverage, project state and immutable events |
| POST | `/contracts/{contractId}/handover/events` | `realestate.contract.manage` plus financial read access | Required | `RecordHandoverEvent(eventKind,occurredOn,evidenceReference,supportCaseId,appointmentOn,recipientPartyId,authorityReference,checklistReference)` records appointment, delivery, return, clearance, refusal and defect events |

`AppointmentScheduled` uses a future `appointmentOn`; `AppointmentCancelled` preserves the history. `KeysDelivered` requires the actual `recipientPartyId` and `checklistReference`. A nonbuyer recipient requires an `authorityReference`. Delivery records physical possession even when clearance has not yet been recorded. `KeysReturned` changes possession to `Returned`; a later delivery is a new immutable event. None of these transfers title, recognizes revenue or settles future installments. A `DefectReported` event requires an existing Support case linked through `POST /api/v1/support/cases/{caseId}/references` with `sourceModule=real-estate-development`, `sourceType=Contract`, and the same contract id. The Support owner also checks legal entity and buyer party. Unknown or unrelated cases fail with `409 realestate.handover_support_case_mismatch`. A repeated operation key with changed payload fails with `409 realestate.handover_idempotency_conflict`.

For the canonical 1,200,000 EGP contract, a completed 900,000 EGP Payments receipt applied to the issued Subledger item leaves `issuedOutstanding=0` and `unissuedFutureAmount=300000`. `financialCoverage=Partial` prevents a false fully paid claim. The later handover event does not change either owner record.

### RE-UX16 / R10 portfolio collection read

`GET /portfolio/collections?asOfDate={date}&currencyCode={code}&developmentId={optionalId}` uses `realestate.contract.read` plus financial read access. It returns `PortfolioCollectionSnapshot` with contract count and consideration, issued original, issued settled, issued outstanding, unissued contractual balance and `coverage`. The issued figures come from Subledger owner positions. Contractual unissued amounts are reported separately to avoid counting one receivable twice. `coverage=CurrentOwnerBalancesNotHistoricalAsOf` explicitly states that the requested date labels the view but does not reconstruct historical owner balances. See the dated portfolio and opening routes below.

### RE-UX17 opening reconciliation

POST `/opening-batches` accepts OpeningManifest with sourceSystem, cutoff, currency, optional subledgerBatchId, historicalControl, arControl and 1–100 rows. Each row includes rowKey, contractId, revision, buyerId, historicalAggregate (nullable), openingAr, future, evidence, optional pendingChequeReference and ownerLineId. Send Idempotency-Key. Changed payload returns 409 realestate.opening_conflict. Duplicate row or contract keys return 400 realestate.opening_invalid.

GET `/opening-batches/{batchId}` and POST suffixes `/validate`, `/reconcile`, `/commit`, `/retry` return OpeningResult with manifest, state and issues. All require subledger.opening.manage, subledger.read, payments.read and invoicing.customer_invoice.read plus realestate.contract.read for GET or realestate.contract.manage for POST. Commit and retry use batch identity. Restricted means inspect issues. Validated permits an atomic link to existing finalized Subledger lines. Linked confirms provenance only. For a pending cheque supply the Payments series UUID in pendingChequeReference. A missing or unmatched future allocation keeps the batch restricted. No historical receipts or financial postings are generated.

### RE-UX14/15 document access and RE-UX18 dated reports

Under `/contracts/{contractId}/handover`, POST `/upload-intents` with fileName, contentType and sizeBytes. Complete the Platform upload via POST `/uploads/{fileRef}/complete`. Supply fileRef on ReadinessEvidence or SignedHandoverEvidence. Only verified files can be attached. GET `/events/{eventId}/download` requires current revision access. The temporary URL expires after two minutes. A file digest verifies content integrity. Specialist authority remains separate. DefectReported requires support.case.read.

GET `/portfolio` and `/portfolio/export` take the collections filters and return source details with owner versions. Export downloads JSON. Posting, application and reversal dates determine the selected balance. A prior revision without sufficient history returns 409. historicalAggregate is separate from issuedSettled. Opening items carry a null invoiceId. Source conflicts must be reconciled before using totals.
