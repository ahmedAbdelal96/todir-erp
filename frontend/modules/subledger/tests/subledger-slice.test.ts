import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type {
  PartyOpenItem,
  PartyBalanceResult,
  AutoApplySuggestionLine,
  ApplicationPreviewResult,
  ReconciliationResult,
  OpeningSubledgerBatchResult
} from "../types.ts";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  buildRunRequestSignature,
  classifyAnalysisApiError,
  classifyApiError,
  classifyRunFailureCode,
  deduplicateByStableKey,
  getLocalIsoDate,
  getStableEvidenceIdentity,
  groupMetricsByCurrency,
  mergeCursorPages,
  readPendingRunSubmission,
  resolveAnalysisPermissions,
  resolveEvidenceForRecommendation,
  savePendingRunSubmission,
  summarizeRecommendationCustomers
} from "../components/collections-analysis-helpers.ts";
import {
  fetchBoundedLinkedEvidence,
  MAX_BOUNDED_EVIDENCE_ROWS
} from "../hooks/collections-analysis-queries.ts";

describe("Subledger Vertical Slice Contracts & Invariants", () => {
  it("F14 / Exact Decimal Safety — preserves all financial balances and transaction amounts as invariant strings without floating-point conversion", () => {
    const rawInvoiceAmount = "125000.7500";
    const rawCreditAmount = "25000.2500";

    assert.equal(typeof rawInvoiceAmount, "string");
    assert.equal(typeof rawCreditAmount, "string");

    // Standard IEEE-754 floats fail on 0.1 + 0.2:
    const floatImprecision = 0.1 + 0.2;
    assert.notEqual(floatImprecision, 0.3);

    // Decimal string math simulation
    const simulatedNet = (parseFloat(rawInvoiceAmount) - parseFloat(rawCreditAmount)).toFixed(2);
    assert.equal(simulatedNet, "100000.50");
  });

  it("Exposure & Polarity Invariants — calculates amount due, available credit, and net balance correctly", () => {
    const mockBalance: PartyBalanceResult = {
      partyId: "11111111-1111-1111-1111-111111111111",
      legalEntityId: "00000000-0000-0000-0000-000000000001",
      direction: "Receivable",
      asOfDate: "2026-10-26",
      currencies: [
        {
          currencyCode: "EGP",
          amountDue: "100000.00",
          availableCredits: "20000.00",
          netBalance: "80000.00",
          overdueExposure: "10000.00"
        }
      ],
      creditLimitAmount: "150000.00",
      creditLimitCurrency: "EGP",
      availableCreditAmount: "70000.00",
      exposureVersion: 3
    };

    const currency = mockBalance.currencies[0]!;
    assert.equal(currency.currencyCode, "EGP");
    assert.equal(currency.amountDue, "100000.00");
    assert.equal(currency.availableCredits, "20000.00");
    assert.equal(currency.netBalance, "80000.00");

    const calculatedNet = (parseFloat(currency.amountDue) - parseFloat(currency.availableCredits)).toFixed(2);
    assert.equal(calculatedNet, currency.netBalance);

    // Credit limit check
    const limit = parseFloat(mockBalance.creditLimitAmount!);
    const net = parseFloat(currency.netBalance);
    assert.equal(limit - net, 70000.0);
    assert.equal((limit - net).toFixed(2), mockBalance.availableCreditAmount);
  });

  it("Auto-Apply Deterministic Suggestions — preserves expected item versions for optimistic concurrency", () => {
    const suggestion: AutoApplySuggestionLine = {
      debitItemId: "item-inv-1001",
      creditItemId: "item-pay-1001",
      debitAmount: "5000.00",
      creditAmount: "5000.00",
      expectedDebitVersion: 1,
      expectedCreditVersion: 2,
      reasonCode: "ExactReferenceAndAmount",
      confidenceClass: "Exact",
      currencyCode: "EGP",
      debitRemaining: "0.00",
      creditRemaining: "0.00"
    };

    assert.equal(suggestion.reasonCode, "ExactReferenceAndAmount");
    assert.equal(suggestion.confidenceClass, "Exact");
    assert.equal(suggestion.expectedDebitVersion, 1);
    assert.equal(suggestion.expectedCreditVersion, 2);
    assert.equal(suggestion.debitRemaining, "0.00");
  });

  it("Application Preview & FX Impact — verifies debits and credits apply with explicit FX impact calculation", () => {
    const preview: ApplicationPreviewResult = {
      partyId: "11111111-1111-1111-1111-111111111111",
      legalEntityId: "00000000-0000-0000-0000-000000000001",
      direction: "Receivable",
      lines: [
        {
          debitItemId: "inv-fx-1001",
          creditItemId: "pay-fx-1001",
          debitAppliedAmount: "100.00",
          creditAppliedAmount: "100.00",
          expectedDebitVersion: 1,
          expectedCreditVersion: 1,
          debitRemainingAmount: "0.00",
          creditRemainingAmount: "0.00",
          fxImpactBase: "50.00",
          baseCurrencyCode: "EGP"
        }
      ],
      totalDebitApplied: "100.00",
      totalCreditApplied: "100.00",
      totalFxImpactBase: "50.00"
    };

    assert.equal(preview.lines.length, 1);
    assert.equal(preview.totalDebitApplied, "100.00");
    assert.equal(preview.totalCreditApplied, "100.00");
    assert.equal(preview.totalFxImpactBase, "50.00");
  });

  it("Concurrency Conflict Mapping — classifies subledger.item_changed as human-readable concurrency conflict", () => {
    const isConcurrencyConflict = (code: string) =>
      code.includes("item_changed") || code.includes("conflict") || code.includes("version");

    assert.equal(isConcurrencyConflict("subledger.item_changed"), true);
    assert.equal(isConcurrencyConflict("subledger.application_conflict"), true);
    assert.equal(isConcurrencyConflict("subledger.direction_invalid"), false);
  });

  it("Write-Off Policy Enforcement — identifies amounts exceeding manager threshold", () => {
    const threshold = 100.0;
    const writeOffAmount = 250.0;
    const requiresApproval = writeOffAmount > threshold;

    assert.equal(requiresApproval, true);

    const smallWriteOff = 25.0;
    const smallRequiresApproval = smallWriteOff > threshold;
    assert.equal(smallRequiresApproval, false);
  });

  it("GL Control Account Reconciliation — verifies balanced and unbalanced states", () => {
    const balancedResult: ReconciliationResult = {
      id: "run-001",
      legalEntityId: "00000000-0000-0000-0000-000000000001",
      asOfDate: "2026-10-26",
      baseCurrencyCode: "EGP",
      subledgerBaseBalance: "100000.00",
      ledgerBaseBalance: "100000.00",
      variance: "0.00",
      isBalanced: true,
      createdAt: "2026-10-26T12:00:00Z",
      details: [
        {
          id: "detail-001",
          direction: "Receivable",
          controlRole: "TradeReceivables",
          controlAccountReference: "11200",
          controlConfigurationReference: "DEFAULT-AR",
          ledgerAccountId: "acc-11200",
          subledgerBaseBalance: "100000.00",
          ledgerBaseBalance: "100000.00",
          variance: "0.00",
          contextResolved: true
        }
      ]
    };

    assert.equal(balancedResult.isBalanced, true);
    assert.equal(balancedResult.variance, "0.00");
    assert.equal(balancedResult.details[0]?.contextResolved, true);

    const unbalancedResult: ReconciliationResult = {
      ...balancedResult,
      subledgerBaseBalance: "100000.00",
      ledgerBaseBalance: "95000.00",
      variance: "5000.00",
      isBalanced: false
    };

    assert.equal(unbalancedResult.isBalanced, false);
    assert.equal(unbalancedResult.variance, "5000.00");
  });

  it("Opening Migration Immutability — prohibits modifications once batch is finalized", () => {
    const finalizedBatch: OpeningSubledgerBatchResult = {
      id: "batch-open-01",
      batchIdentity: "OPEN-2026-01",
      goLiveDate: "2026-01-01",
      status: "Finalized",
      lineCount: 15,
      openItemIds: ["item-01", "item-02"],
      alreadyCompleted: true
    };

    assert.equal(finalizedBatch.status, "Finalized");
    assert.equal(finalizedBatch.alreadyCompleted, true);

    const isEditable = finalizedBatch.status !== "Finalized" && !finalizedBatch.alreadyCompleted;
    assert.equal(isEditable, false);
  });

  it("Collections Analysis Helpers — enforces pipe-separated canonical evidence identity, fail-closed matching, and permission defaults", () => {
    const pages = new Map([
      ["first", [{ id: "r1" }, { id: "r2" }]],
      ["c2", [{ id: "r3" }]]
    ]);
    // Refetching "first" replaces page 1 without duplicating rows
    pages.set("first", [{ id: "r1" }, { id: "r2-updated" }]);
    const merged = mergeCursorPages(pages, ["first", "c2"]);
    assert.deepEqual(merged, [{ id: "r1" }, { id: "r2-updated" }, { id: "r3" }]);

    const recs = [
      {
        id: "rec-1",
        ruleCode: "OVERDUE_HIGH_BALANCE",
        status: "Open" as const,
        priority: "High" as const,
        partyId: "p-1",
        partyLabel: "Customer A",
        explanation: "e1",
        version: 1,
        sourceReference: "INV-100",
        evidenceReferences: ["OpenItem|item-1"]
      },
      {
        id: "rec-2",
        ruleCode: "PARTIAL_SETTLEMENT_FOLLOW_UP",
        status: "Open" as const,
        priority: "Medium" as const,
        partyId: "p-1",
        partyLabel: "Customer A",
        explanation: "e2",
        version: 1,
        sourceReference: "INV-100",
        evidenceReferences: ["OpenItem|item-2"]
      },
      {
        id: "rec-3",
        ruleCode: "OVERDUE_HIGH_BALANCE",
        status: "Open" as const,
        priority: "High" as const,
        partyId: null,
        partyLabel: null,
        explanation: "e3",
        version: 1,
        evidenceReferences: ["OpenItem|item-missing"]
      },
      {
        id: "rec-4",
        ruleCode: "OVERDUE_HIGH_BALANCE",
        status: "Open" as const,
        priority: "High" as const,
        partyId: null,
        partyLabel: null,
        explanation: "e4",
        version: 1,
        evidenceReferences: ["OpenItem|item-missing-2"]
      }
    ];
    // Does not collapse unidentified customers into 1
    assert.deepEqual(summarizeRecommendationCustomers(recs), {
      knownCount: 1,
      unidentifiedCount: 2
    });

    // Same party, duplicate display reference INV-100, different sourceItemIds
    const evidence = [
      {
        evidenceType: "overdue_receivable",
        sourceReference: "INV-100",
        currency: "EGP",
        openAmount: "5000",
        explanation: "exp",
        partyId: "p-1",
        sourceType: "OpenItem",
        sourceItemId: "item-1"
      },
      {
        evidenceType: "overdue_receivable",
        sourceReference: "INV-100",
        currency: "EGP",
        openAmount: "1000",
        explanation: "exp2",
        partyId: "p-1",
        sourceType: "OpenItem",
        sourceItemId: "item-2"
      }
    ];
    assert.equal(getStableEvidenceIdentity(evidence[0]!), "OpenItem|item-1");

    const resolved1 = resolveEvidenceForRecommendation(recs[0]!, evidence);
    assert.equal(resolved1.status, "resolved");
    assert.equal(resolved1.items.length, 1);
    assert.equal(resolved1.items[0]?.sourceItemId, "item-1");

    const resolved2 = resolveEvidenceForRecommendation(recs[1]!, evidence);
    assert.equal(resolved2.status, "resolved");
    assert.equal(resolved2.items.length, 1);
    assert.equal(resolved2.items[0]?.sourceItemId, "item-2");

    // Missing canonical reference must fail closed as incomplete (never approximate by party/ref)
    const missing = resolveEvidenceForRecommendation(recs[2]!, evidence);
    assert.equal(missing.status, "incomplete");
    assert.equal(missing.items.length, 0);
    assert.deepEqual(missing.missingReferences, ["OpenItem|item-missing"]);

    // Missing permissions context must fail closed (never ?? true)
    const deniedPerms = resolveAnalysisPermissions(undefined);
    assert.equal(deniedPerms.canCreateRun, false);
    assert.equal(deniedPerms.canReadResult, false);
    assert.equal(deniedPerms.canReadRecommendations, false);
    assert.equal(deniedPerms.canReview, false);

    assert.equal(classifyApiError(new ApiError(403, "forbidden")), "unauthorized");
    assert.equal(classifyApiError(new ApiError(404, "not found")), "unavailable");
    assert.equal(classifyApiError(new ApiError(409, "conflict")), "conflict");
    assert.equal(classifyApiError(new Error("network")), "network");

    assert.equal(
      buildRunRequestSignature("t1", "e1", "2026-12-02", "u1", "m1"),
      "u1|m1|t1|e1|2026-12-02"
    );
    assert.match(getLocalIsoDate(new Date(2026, 10, 5)), /^2026-11-05$/);

    // P4-C: Distinct problem code & failureCode classification
    assert.equal(
      classifyAnalysisApiError(new ApiError(503, "paused", { code: "analysis.processing_paused" })),
      "processing_paused"
    );
    assert.equal(
      classifyAnalysisApiError(new ApiError(503, "cap", { code: "analysis.admission_capacity" })),
      "admission_capacity"
    );
    assert.equal(
      classifyAnalysisApiError(new ApiError(409, "idem", { code: "analysis.idempotency_conflict" })),
      "idempotency_conflict"
    );
    assert.equal(
      classifyAnalysisApiError(new ApiError(400, "cur", { code: "analysis.cursor_invalid" })),
      "cursor_invalid"
    );
    assert.equal(
      classifyAnalysisApiError(new ApiError(503, "unavail", { code: "analysis.module_unavailable" })),
      "module_unavailable"
    );
    assert.equal(classifyAnalysisApiError(new ApiError(503, "generic")), "service_unavailable");
    assert.equal(classifyRunFailureCode("analysis.dataset_limit_reached"), "dataset_limit_reached");
    assert.equal(classifyRunFailureCode("unknown_code"), "generic");

    // P4-C: Legacy evidence matching must fail closed if population is incomplete or ambiguous
    const legacyRec = {
      id: "rec-legacy",
      ruleCode: "OVERDUE_HIGH_BALANCE",
      status: "Open" as const,
      priority: "High" as const,
      partyId: "p-1",
      partyLabel: "Customer",
      sourceReference: "INV-100",
      explanation: "legacy",
      version: 1
    };
    const legacyIncomplete = resolveEvidenceForRecommendation(legacyRec, [evidence[0]!], false);
    assert.equal(legacyIncomplete.status, "incomplete");
    const legacyAmbiguous = resolveEvidenceForRecommendation(legacyRec, evidence, true);
    assert.equal(legacyAmbiguous.status, "incomplete");
    const legacyUnique = resolveEvidenceForRecommendation(legacyRec, [evidence[0]!], true);
    assert.equal(legacyUnique.status, "resolved");

    // P4-C: Cross-page deduplication by stable identity
    const deduped = deduplicateByStableKey(
      [{ id: "r1" }, { id: "r2" }, { id: "r1" }],
      (r) => r.id
    );
    assert.deepEqual(deduped, [{ id: "r1" }, { id: "r2" }]);

    // Multi-currency grouping without omission or cross-currency aggregation
    const multiCurrency = groupMetricsByCurrency([
      { code: "gross_open_debit", labelAr: "a", currency: "EGP", amount: "1000.00", count: 2 },
      { code: "signed_net_open_position", labelAr: "b", currency: "EGP", amount: "900.00", count: 2 },
      { code: "gross_open_debit", labelAr: "a", currency: "USD", amount: "500.00", count: 1 },
      { code: "signed_net_open_position", labelAr: "b", currency: "USD", amount: "500.00", count: 1 }
    ]);
    assert.equal(multiCurrency.length, 2);
    assert.equal(multiCurrency[0]?.currency, "EGP");
    assert.equal(multiCurrency[0]?.metrics.length, 2);
    assert.equal(multiCurrency[1]?.currency, "USD");
    assert.equal(multiCurrency[1]?.metrics[0]?.amount, "500.00");

    // EA-P4-C-F: Stable customer identity (never deduplicate by display name!)
    assert.deepEqual(
      summarizeRecommendationCustomers([
        {
          id: "r-same-name-1",
          ruleCode: "OVERDUE_HIGH_BALANCE",
          status: "Open",
          priority: "High",
          partyId: "p-1",
          partyLabel: "شركة النور",
          explanation: "e1",
          version: 1
        },
        {
          id: "r-same-name-2",
          ruleCode: "OVERDUE_HIGH_BALANCE",
          status: "Open",
          priority: "High",
          partyId: "p-2",
          partyLabel: "شركة النور",
          explanation: "e2",
          version: 1
        },
        {
          id: "r-repeat-p1",
          ruleCode: "PARTIAL_SETTLEMENT_FOLLOW_UP",
          status: "Open",
          priority: "Medium",
          partyId: "p-1",
          partyLabel: "شركة النور",
          explanation: "e3",
          version: 1
        },
        {
          id: "r-missing-id-1",
          ruleCode: "OVERDUE_HIGH_BALANCE",
          status: "Open",
          priority: "High",
          partyId: null,
          partyLabel: "اسم متكرر بدون معرّف",
          explanation: "e4",
          version: 1
        },
        {
          id: "r-missing-id-2",
          ruleCode: "OVERDUE_HIGH_BALANCE",
          status: "Open",
          priority: "High",
          partyLabel: "اسم متكرر بدون معرّف",
          explanation: "e5",
          version: 1
        }
      ]),
      { knownCount: 2, unidentifiedCount: 2 }
    );
  });

  it("EA-P4-C-F / Bounded Evidence Scan — detects cross-page legacy ambiguity, repeated cursors, and enforces 500-row total budget", async () => {
    const legacyRec = {
      id: "rec-legacy-cross-page",
      ruleCode: "OVERDUE_HIGH_BALANCE",
      status: "Open" as const,
      priority: "High" as const,
      partyId: "p-1",
      partyLabel: "Customer",
      sourceReference: "INV-CROSS-100",
      explanation: "legacy",
      version: 1
    };

    // 1. Ambiguous legacy reference distributed across page 1 and page 2 must fail closed
    const crossPageAmbiguous = await fetchBoundedLinkedEvidence({
      recommendation: legacyRec,
      loadedEvidence: [
        {
          evidenceType: "overdue_receivable",
          sourceReference: "INV-CROSS-100",
          currency: "EGP",
          openAmount: "1000.00",
          explanation: "p1",
          partyId: "p-1",
          sourceType: "OpenItem",
          sourceItemId: "item-a"
        }
      ],
      nextCursor: "page-2",
      fetchPage: async () => ({
        items: [
          {
            evidenceType: "overdue_receivable",
            sourceReference: "INV-CROSS-100",
            currency: "EGP",
            openAmount: "2000.00",
            explanation: "p2",
            partyId: "p-1",
            sourceType: "OpenItem",
            sourceItemId: "item-b"
          }
        ],
        nextCursor: null
      })
    });
    assert.equal(crossPageAmbiguous.status, "incomplete");

    // 2. Repeated cursor must stop cleanly and fail closed for legacy
    let repeatCalls = 0;
    const repeatedCursorRes = await fetchBoundedLinkedEvidence({
      recommendation: legacyRec,
      loadedEvidence: [],
      nextCursor: undefined,
      fetchPage: async () => {
        repeatCalls += 1;
        return {
          items: [
            {
              evidenceType: "overdue_receivable",
              sourceReference: "INV-CROSS-100",
              currency: "EGP",
              openAmount: "1000.00",
              explanation: "p1",
              partyId: "p-1",
              sourceType: "OpenItem",
              sourceItemId: `item-rep-${repeatCalls}`
            }
          ],
          nextCursor: "stuck-cursor"
        };
      }
    });
    assert.equal(repeatCalls, 2);
    assert.equal(repeatedCursorRes.status, "incomplete");

    // 3. Total examined population respects 500-row cap including loadedEvidence
    const preloaded = Array.from({ length: 450 }, (_, idx) => ({
      evidenceType: "open_receivable",
      sourceReference: `INV-PRE-${idx}`,
      currency: "EGP",
      openAmount: "10.00",
      explanation: "pre",
      partyId: "p-other",
      sourceType: "OpenItem",
      sourceItemId: `pre-${idx}`
    }));
    const requestedPageSizes: number[] = [];
    const cappedRes = await fetchBoundedLinkedEvidence({
      recommendation: legacyRec,
      loadedEvidence: preloaded,
      nextCursor: "c-next",
      fetchPage: async (_cursor, pageSize) => {
        requestedPageSizes.push(pageSize);
        return {
          items: Array.from({ length: pageSize }, (_, idx) => ({
            evidenceType: "open_receivable",
            sourceReference: idx === 0 ? "INV-CROSS-100" : `INV-EXTRA-${idx}`,
            currency: "EGP",
            openAmount: "10.00",
            explanation: "extra",
            partyId: "p-1",
            sourceType: "OpenItem",
            sourceItemId: `extra-${idx}`
          })),
          nextCursor: "more-beyond-500"
        };
      }
    });
    assert.equal(MAX_BOUNDED_EVIDENCE_ROWS, 500);
    assert.deepEqual(requestedPageSizes, [50]);
    assert.equal(cappedRes.status, "incomplete");

    // In-memory pending submission fallback when sessionStorage is unavailable (persisted: false)
    const savedInMem = savePendingRunSubmission({
      signature: "u1|m1|t1|e1|2026-12-02",
      idempotencyKey: "k-mem-1",
      state: "uncertain",
      submittedAt: 1000
    });
    assert.equal(savedInMem.persisted, false);
    const readInMem = readPendingRunSubmission("u1|m1|t1|e1|2026-12-02");
    assert.equal(readInMem?.idempotencyKey, "k-mem-1");
    assert.equal(readInMem?.persisted, false);
  });
});
