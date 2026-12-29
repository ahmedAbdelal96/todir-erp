# Real Estate Development (R01–R06) Backend → Frontend Handoff

Canonical pack: `docs/modules/34_ERP_SAAS_REAL_ESTATE_DEVELOPMENT_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`

Scope: **R01–R04 Backend & PostgreSQL (`BACKEND COMPLETE — R01–R04 API HANDOFF`)**.
Sections below extend the baseline through R05–R06 collections and amendment evidence. Legal effectiveness, property billing issuance, cheque recognition, concession posting, release and refund liability require specialist decisions. R07–R10 are outside this handoff.

---

## 1. Base Route, Authentication, Idempotency & Concurrency

- **Base prefix**: `/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}`
- **Authentication**: Cookie session + `X-CSRF-TOKEN` header (obtained from `GET /api/v1/auth/csrf` and `POST /api/v1/auth/login`).
- **Module Lifecycle Enforcement**: All routes enforce `real-estate-development` entitlement and tenant/legal-entity activation (`403 realestate.module_unavailable` when disabled/unentitled).
- **Idempotency**: All mutating `POST` commands (except `/identities`, `/offers/preview`, and `/holds/expire`) require `Idempotency-Key` header (1–200 chars). Replaying the same key + payload returns the persisted result without re-executing; reusing a key with a different payload returns `409 realestate.idempotency_conflict`.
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

### Signed schedule maturity (R05 prerequisite)

For POST /contracts (realestate.contract.manage), supply a date only for FixedDate. In the returned contract and GET /contracts/{contractId}, schedule[].dueDate for ContractDate is the recorded signedOn date plus optional daysAfterBasis (0–36500 calendar days). GET /contracts/{contractId}/installments returns the same calculation in installments[].dueDate. Both reads require realestate.contract.read. Signing on 2026-12-29 yields 2026-12-29 for a down payment with no offset and 2027-01-03 with five days. FixedDate retains its original date. EventTriggered remains null without qualifying evidence. Do not derive delinquency from null or infer collection authority, legal effect or outstanding debt from these dates.

RecurringCalendar requires one signed row per occurrence with calendar.monthsFromSignature (0–1200) and calendar.rollRule. MonthEnd selects the final day of the target Gregorian month. SameDayOrLast selects the signature day capped at that month's last day. Each calculation starts at signedOn. No weekend or holiday adjustment is implied. Incompatible basis, calendar and offset combinations return realestate.contract_schedule_due_date_invalid. Offer projections based on priceDate cannot establish signed terms. Reading leaves the stored revision unchanged.

### RE-UX06 issued items and receipt applications

Under the entity route, POST /issued-obligations accepts IssuedObligation (contractId, revision, sequence, invoiceId, openItemId, buyerId, evidence). This is a factual match to a pre-existing invoice debit. The amount, party, date, currency, entity, active revision and invoice identity must match. A pending specialist decision stays pending. The operation cannot issue a legal receivable or reserve future credit.

POST /receipt-applications accepts ApplyInstallmentReceipt (paymentId, applicationDate, settlementDate, lines of contractId, revision, sequence, amount). Supply 1–50 distinct mapped targets for one buyer and currency. Use Payments incoming and complete commands once for cash or bank transfers. Reuse an existing completed receipt, including a converted reservation deposit. Keep the same Idempotency-Key and body on timeout. The owner returns batchId, applicationIds and alreadyApplied. A changed payload conflicts. Retry only the allocation when the receipt exists. An unallocated balance stays with the payment.

GET /contracts/{contractId}/issued-obligations returns the mapped subset in sequence order, bounded by the signed schedule. Empty does not imply zero due. Each CollectionPosition includes original, settled, outstanding, currency, dueDate, scheduleReference, ownerVersion and application history. Deduplicate creditRemaining by creditItemId. ReversedOn records a correction. Use the owner's current outstanding amount. A reversed application does not imply a cash reversal.

All three require subledger.read, payments.read and invoicing.customer_invoice.read. Reads require realestate.contract.read. Commands require realestate.contract.manage, subledger.application.create and Idempotency-Key. Errors include realestate.issued_item_mismatch, realestate.obligation_link_conflict, realestate.issued_item_required, payments.idempotency_conflict and payments.application_over_available. Refresh owner records before any corrected allocation.

### RE-UX07 cheque evidence

Optional face.allocations requires subledger.statement.read. Supply 1–100 distinct openItemId and amount pairs from issued obligations for the same buyer and currency. Their sum cannot exceed the cheque amount. Repeat the intended allocations on replacement. Omitting allocations leaves the new face unassigned. Each verified statement installment exposes instruments with seriesId, instrumentId, maturity, state, faceAllocation and activeCoverage. Returned and cancelled paper retains its face allocation with zero active coverage. Coverage describes paper only. Several instruments can refer to the same obligation, and subsequent settlements can leave coverage above outstanding. Never subtract it from outstanding or add it to receipts.

Payments owns GET and POST /api/v1/payments/legal-entities/{entityId}/instruments/{seriesId}/events. GET requires payments.read and returns up to 100 events in version order after the optional afterVersion cursor. POST accepts InstrumentCommand (eventType, expectedVersion, occurredOn, custodian, evidenceReference, face) and Idempotency-Key. Use a stable seriesId matching the first instrumentId. Face is required for Received and Replaced only, with instrumentId, partyId, beneficiary, bank, numberLastFour, maturity, amount and currency. Send only the four-digit suffix. Never include an account number or scan in free text.

Received may be PendingMaturity. Transferred records custody. Presented requires maturity. Returned permits replacement by a distinct instrument for the same party, beneficiary, amount and currency. Replaced retains the prior identity. Cancelled ends an eligible series. ClearanceReported yields AwaitingBankVerification. FinancialEffect stays Restricted under RE-F2. Do not mark a receipt paid or create a new payment on the basis of a custody event. Reads preserve previous paper even after replacement. Commands use payments.incoming.create, with payments.cancel_pending for replacement or cancellation and payments.provider.reconcile for reported outcomes. Refresh history after a 409 version or key conflict.

### RE-UX08 and RE-UX16 collections

GET /collections?agingDate=2026-12-29 supports optional buyerId and contractId. Page and pageSize default to 1 and 50 with 100 rows maximum. The page is ordered by signature descending, contract ID, then signed row order. AgingDate classifies maturity against current owner balances and does not reconstruct a historical statement. The report covers recorded non-blocked sales only. Joint buyers share the same contractual row. Never sum several buyer views to get portfolio totals.

StatementInstallment retains the contracted amount separately from nullable outstanding, a linked CollectionPosition, and Conditional, Future, Due, Overdue, Settled or PastDateUnverified maturity. A missing link cannot establish a zero or prove overdue debt. VerifiedPage covers only the returned page. Check hasMore. Receipts are deduplicated by payment ID. Use Payments state for reversal status. Application creditRemaining is the raw open-item amount and is not sufficient for a new allocation.

GET /collections/customers/{buyerId}/sources uses the same page bounds with independent moreCredits and moreInstruments flags. CreditPosition carries remaining only for matched completed cash or bank-transfer sources. Legacy sourceReference without a Payments identity is Unverified. Do not treat a reversed receipt's open credit as spendable. Instruments describe the party's paper, including previouslyReturned, without implying coverage of a particular contract. Both routes also require subledger.statement.read.

POST /contracts/{contractId}/schedule-events records authorized evidence for a matching signed EventTriggered triggerReference. Requires realestate.contract.manage, realestate.authority.verify and Idempotency-Key. Send revision, sequence, occurrenceDate, triggerReference and evidenceReference. An unrelated reference returns realestate.trigger_mismatch. A different occurrence for the same signed row conflicts. No automatic event is inferred from age or planned handover. A legacy row without a named trigger stays conditional.

### RE-UX09a and RE-UX09b

POST /contracts/{contractId}/amendments/preview accepts AmendmentTerms with kind, expectedRevision, effectiveOn, reason, authorityReference and evidenceReference. Reschedule selects sequences and replacements with fresh increasing sequence identities, fixed future dates and preserved component totals. EarlySettlement accepts concession as a proposal. POST /contracts/{contractId}/amendments takes terms and previewToken with Idempotency-Key. Reuse the key on lost response. Refresh after realestate.amendment_stale. GET on the same path returns history newest first, page size 20. Requires financial reads and subledger.statement.read plus contract read for history, manage for commands and authority.verify to record.

CommercialRevision changes the commercial schedule only. Restricted preserves the original schedule. PendingReview cannot waive debt or imply collection. ConfirmedOpen is issued open only. CommercialRemaining is consideration less confirmed settlements. ProposedRemaining is a scenario, never the owner balance.

### RE-UX11a and RE-UX11b

Use the amendment routes for Assignment with newBuyerId and optional privateConsideration, or Swap with targetRightId and replacementPrice. PendingReview preserves all original parties, receipts and claims. Private consideration never enters developer cash. Swap validates active released rights under the same legal seller and rechecks availability inside the claim lock. A competing claim returns realestate.swap_target_unavailable. No reservation or release is implied by a preview or a recorded proposal. No authorized legal transfer path is active under RE-G02.

### RE-UX10 cancellation and refund

Record Cancellation through the amendment routes. Termination and Refund require the Cancellation record ID in priorActionId. Release requires the Termination record ID. These are separate evidence records. Restricted never frees a right or creates a payable. Refund also takes refundRequested against the existing converted deposit. No fee is inferred from a difference.

GET /contracts/{contractId}/amendments/{reviewId}/refund reads a RefundPosition. Independently authorized Payments refunds for that original receipt use the correlation reason RE- followed by the review UUID without hyphens. Use the Payments refund draft and completion APIs with separate stable keys, payments.refund.create and payments.complete_manual. Draft payments are pending, completed outflows are paid. RemainingRequested compares the request with actual payments. It is not authorization to pay or an accounting liability. An excess needs reconciliation.

### Route and recovery index

The following paths are relative to the Real Estate prefix unless the owner is named. All mutating commands require the session CSRF token. The preview has no side effects. Supply a stable Idempotency-Key for all writes. A mutation returns HTTP 200 with the object shown below. A 409 requires checking the original operation and current owner state before changing intent. Do not retry rejected validation as a new cash movement.

| Journey | Method and path | Request → successful result |
| --- | --- | --- |
| RE-UX06 | POST /issued-obligations | IssuedObligation → IssuedObligation |
| RE-UX06 | POST /receipt-applications | ApplyInstallmentReceipt → SubledgerApplicationResult |
| RE-UX06, 16 | GET /contracts/{contractId}/issued-obligations | CollectionPosition[] |
| RE-UX07 | Payments POST /instruments/{seriesId}/events | InstrumentCommand → InstrumentEvent |
| RE-UX07 | Payments GET /instruments/{seriesId}/events | afterVersion → InstrumentEvent[] |
| RE-UX08, 16 | GET /collections | agingDate, contractId?, buyerId?, page?, pageSize? → CollectionStatement |
| RE-UX08, 16 | GET /collections/customers/{buyerId}/sources | page?, pageSize? → CustomerCollectionSources |
| RE-UX08 | POST /contracts/{contractId}/schedule-events | ScheduleEvent → ScheduleEvent |
| RE-UX09a–11b | POST /contracts/{contractId}/amendments/preview | AmendmentTerms → AmendmentPreview |
| RE-UX09a–11b | POST /contracts/{contractId}/amendments | RecordAmendment → AmendmentRecord |
| RE-UX09a–11b | GET /contracts/{contractId}/amendments | page? → AmendmentRecord[] |
| RE-UX10 | GET /contracts/{contractId}/amendments/{reviewId}/refund | RefundPosition |

Payments prefix is /api/v1/payments/legal-entities/{entityId}. POST /incoming uses CreatePaymentRequest and payments.incoming.create. POST /{paymentId}/complete uses payments.complete_manual. POST /{paymentId}/refunds uses CreateRefundRequest and payments.refund.create. Cash requires payments.cashbox.use. Reverse a confirmed misallocation through POST /api/v1/subledger/applications/{applicationId}/reverse with subledger.application.reverse. Only an actual cash correction uses Payments POST /{paymentId}/reverse with payments.reverse.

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

The response identifies one batch and two application IDs. On replay alreadyApplied is true. The credit remains 10,000 once. Unlinked obligations cannot consume that credit here. No pre-issue earmark exists. In Development Seed, NILE-2026-302 is an imported 1,200,000 EGP agreement pending reconciliation. It has a 240,000 signature installment, an 80,000 fixed installment, and an 880,000 conditional installment. The financial amounts are unknown until mapped. This seed is distinct from the settled acceptance fixtures.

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
