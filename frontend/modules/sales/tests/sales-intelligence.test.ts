import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  buildSalesRunRequestSignature,
  classifyRecommendationsState,
  classifySalesAnalysisError,
  classifySalesRunFailureCode,
  classifySourceReliability,
  clearPendingSalesSubmission,
  computePreviousPeriodPreview,
  getStableEvidenceIdentity,
  isUuidLike,
  readPendingSalesSubmission,
  resolveDimensionLabel,
  resolveEvidenceForRecommendation,
  resolveSalesBranchScope,
  resolveSalesAnalysisPermissions,
  savePendingSalesSubmission
} from "../components/sales-intelligence-helpers.ts";
import type {
  AnalysisEvidence,
  AnalysisRecommendation,
  SalesAnalysisDetails
} from "../services/sales-intelligence-api.ts";

describe("Sales Intelligence helpers", () => {
  it("inherits a single authorized branch and exposes a choice only for multiple branches", () => {
    const oneBranch = resolveSalesBranchScope(
      [{ id: "b1", legalEntityId: "le1", code: "MAIN", name: "Main Branch" }],
      "le1",
      "b1"
    );
    assert.equal(oneBranch.hasMeaningfulChoice, false);
    assert.equal(oneBranch.effectiveBranchId, "b1");
    assert.equal(oneBranch.initialMode, "all");

    const multipleBranches = resolveSalesBranchScope(
      [
        { id: "b1", legalEntityId: "le1", code: "MAIN", name: "Main Branch" },
        { id: "b2", legalEntityId: "le1", code: "BR-02", name: "Second Branch" }
      ],
      "le1",
      "b1",
      "all"
    );
    assert.equal(multipleBranches.hasMeaningfulChoice, true);
    assert.equal(multipleBranches.effectiveBranchId, null);
  });
  it("fails closed for permissions and enforces read-only mode", () => {
    const granted = new Set([
      "analysis.catalog.read",
      "analysis.sales-intelligence.run.create",
      "analysis.sales-intelligence.run.cancel",
      "analysis.sales-intelligence.history.read",
      "analysis.sales-intelligence.result.read",
      "analysis.sales-intelligence.evidence.read",
      "analysis.sales-intelligence.recommendation.read",
      "analysis.sales-intelligence.recommendation.review"
    ]);
    const rw = resolveSalesAnalysisPermissions((code) => granted.has(code), false);
    assert.equal(rw.canCreateRun, true);
    assert.equal(rw.canCancelRun, true);
    assert.equal(rw.canReviewRecommendations, true);

    const ro = resolveSalesAnalysisPermissions((code) => granted.has(code), true);
    assert.equal(ro.canCreateRun, false);
    assert.equal(ro.canCancelRun, false);
    assert.equal(ro.canReviewRecommendations, false);
    assert.equal(ro.canReadResult, true);
  });

  it("classifies backend sales-intelligence error and failure codes accurately", () => {
    const paused = classifySalesAnalysisError(
      new ApiError(503, "Paused", { code: "analysis.processing_paused" })
    );
    assert.equal(paused.category, "processingPaused");
    assert.equal(paused.canRecoverSubmission, false);

    const capacity = classifySalesAnalysisError(
      new ApiError(429, "Busy", { code: "analysis.admission_capacity" })
    );
    assert.equal(capacity.category, "admissionCapacity");

    const partyErr = classifySalesAnalysisError(
      new ApiError(400, "Unsupported", { code: "analysis.sales_party_filter_unsupported" })
    );
    assert.equal(partyErr.category, "partyFilterUnsupported");
    assert.equal(partyErr.isPermanentValidation, true);

    const network = classifySalesAnalysisError(new TypeError("Failed to fetch"));
    assert.equal(network.category, "network");
    assert.equal(network.canRecoverSubmission, true);

    assert.equal(
      classifySalesRunFailureCode("analysis.sales_dataset_limit_exceeded"),
      "datasetLimit"
    );
    assert.equal(
      classifySalesRunFailureCode("analysis.sales_population_limit"),
      "datasetLimit"
    );
    assert.equal(
      classifySalesRunFailureCode("analysis.sales_duplicate_identity_conflict"),
      "duplicateIdentityConflict"
    );
  });

  it("computes equal-length preceding comparison period and rejects invalid ranges", () => {
    const preview = computePreviousPeriodPreview("2026-03-01", "2026-03-31");
    assert.deepEqual(preview, {
      comparisonFrom: "2026-01-29",
      comparisonTo: "2026-02-28",
      dayCount: 31
    });
    assert.equal(computePreviousPeriodPreview("2026-04-01", "2026-03-01"), null);
  });

  it("never exposes raw GUIDs as customer, product, or branch labels", () => {
    const unknownPartyGuid = "11111111-2222-3333-4444-555555555555";
    const label = resolveDimensionLabel(
      { dimension: "customer", identity: `party:${unknownPartyGuid}` },
      "ar",
      {
        unattributedCustomerLabel: "مبيعات لعملاء غير محددين",
        unattributedProductLabel: "بنود غير منسوبة لمنتج",
        branchlessLabel: "بدون فرع محدد",
        historicalCustomerPrefix: "عميل مسجل",
        historicalProductPrefix: "منتج مسجل",
        historicalBranchPrefix: "فرع مسجل"
      }
    );
    assert.equal(isUuidLike(label), false);
    assert.ok(!label.includes(unknownPartyGuid));
    assert.ok(label.length > 0);

    const unknownBranchGuid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    const branchLabel = resolveDimensionLabel(
      { dimension: "branch", identity: `branch:${unknownBranchGuid}` },
      "ar",
      {
        unattributedCustomerLabel: "مبيعات لعملاء غير محددين",
        unattributedProductLabel: "بنود غير منسوبة لمنتج",
        branchlessLabel: "بدون فرع محدد",
        historicalCustomerPrefix: "عميل مسجل",
        historicalProductPrefix: "منتج مسجل",
        historicalBranchPrefix: "فرع مسجل"
      }
    );
    assert.equal(isUuidLike(branchLabel), false);
    assert.ok(!branchLabel.includes(unknownBranchGuid));
    assert.ok(branchLabel.startsWith("فرع مسجل"));

    const unattributed = resolveDimensionLabel(
      { dimension: "product", identity: "unattributed-product" },
      "ar",
      {
        unattributedCustomerLabel: "مبيعات لعملاء غير محددين",
        unattributedProductLabel: "بنود غير منسوبة لمنتج",
        branchlessLabel: "بدون فرع محدد",
        historicalCustomerPrefix: "عميل مسجل",
        historicalProductPrefix: "منتج مسجل",
        historicalBranchPrefix: "فرع مسجل"
      }
    );
    assert.equal(unattributed, "بنود غير منسوبة لمنتج");
  });

  it("distinguishes policy-disabled, suppressed, empty, and populated recommendations", () => {
    const baseDetails: SalesAnalysisDetails = {
      currencySummaries: [],
      channels: [],
      dimensions: [],
      suppressedMetrics: [],
      coverage: [],
      completeness: "Complete",
      dateBasis: "DocumentDate",
      currentFrom: "2026-03-01",
      currentToExclusive: "2026-04-01",
      comparisonFrom: "2026-01-29",
      comparisonToExclusive: "2026-03-01",
      recommendationPolicyVersion: "disabled"
    };

    assert.equal(
      classifyRecommendationsState(baseDetails, [], 0),
      "disabled"
    );
    assert.equal(
      classifyRecommendationsState(
        { ...baseDetails, recommendationPolicyVersion: "v1" },
        ["analysis.sales_recommendations_suppressed_incomplete_sources"],
        0
      ),
      "suppressed"
    );
    assert.equal(
      classifyRecommendationsState(
        { ...baseDetails, recommendationPolicyVersion: "v1" },
        ["analysis.sales_recommendations_no_material_observations"],
        0
      ),
      "empty"
    );
    assert.equal(
      classifyRecommendationsState(
        { ...baseDetails, recommendationPolicyVersion: "v1" },
        [],
        2
      ),
      "populated"
    );
  });

  it("classifies source reliability as Complete, PartialWithWarnings, or NotReady", () => {
    assert.equal(classifySourceReliability([], []), "NotReady");
    assert.equal(
      classifySourceReliability(
        [
          {
            source: "invoicing",
            period: "Current",
            includedDocuments: 5,
            includedLines: 5,
            status: "NotReady",
            warnings: [],
            populationBoundaryProven: false,
            watermarkAvailable: false
          }
        ],
        []
      ),
      "NotReady"
    );
    assert.equal(
      classifySourceReliability(
        [
          {
            source: "invoicing",
            period: "Current",
            includedDocuments: 5,
            includedLines: 5,
            status: "PartialWithWarnings",
            warnings: [],
            populationBoundaryProven: true,
            watermarkAvailable: true
          }
        ],
        []
      ),
      "PartialWithWarnings"
    );
    assert.equal(
      classifySourceReliability(
        [
          {
            source: "invoicing",
            period: "Current",
            includedDocuments: 5,
            includedLines: 5,
            status: "Complete",
            warnings: [],
            populationBoundaryProven: true,
            watermarkAvailable: true
          }
        ],
        []
      ),
      "Complete"
    );
  });

  it("resolves evidence across current and comparison populations using stable identities", () => {
    const evCurrent: AnalysisEvidence = {
      evidenceType: "commercial_sale",
      sourceReference: "INV-2026-001",
      currency: "EGP",
      openAmount: "1500.00",
      explanation: "Current sale",
      sourceType: "invoice",
      sourceItemId: "doc-1",
      analysisPeriod: "Current"
    };
    const evComparison: AnalysisEvidence = {
      evidenceType: "commercial_sale",
      sourceReference: "INV-2026-000",
      currency: "EGP",
      openAmount: "2200.00",
      explanation: "Previous sale",
      sourceType: "invoice",
      sourceItemId: "doc-0",
      analysisPeriod: "Comparison"
    };
    const rec: AnalysisRecommendation = {
      id: "rec-1",
      ruleCode: "SALES_DECLINE",
      priority: "High",
      currency: "EGP",
      amount: "-700.00",
      explanation: "Decline",
      evidenceReferences: ["INV-2026-001", "INV-2026-000", "MISSING-REF"],
      status: "Open"
    };

    assert.equal(getStableEvidenceIdentity(evCurrent), "invoice|doc-1");
    const resolution = resolveEvidenceForRecommendation(rec, [evCurrent, evComparison]);
    assert.equal(resolution.resolved.length, 2);
    assert.deepEqual(resolution.unresolvedRefs, ["MISSING-REF"]);
  });

  it("reports in-memory fallback honestly when sessionStorage is unavailable", () => {
    const signature = buildSalesRunRequestSignature({
      tenantId: "t1",
      legalEntityId: "le1",
      branchId: null,
      fromDate: "2026-03-01",
      toDate: "2026-03-31",
      dateBasis: "DocumentDate"
    });
    const saved = savePendingSalesSubmission("t1", "le1", "u1", {
      signature,
      idempotencyKey: "idem-1",
      createdAt: "2026-03-31T10:00:00Z",
      legalEntityId: "le1",
      branchId: null,
      fromDate: "2026-03-01",
      toDate: "2026-03-31",
      dateBasis: "DocumentDate"
    });
    assert.equal(saved.persistedToSession, false);
    const readBack = readPendingSalesSubmission("t1", "le1", "u1");
    assert.equal(readBack?.idempotencyKey, "idem-1");
    clearPendingSalesSubmission("t1", "le1", "u1");
    assert.equal(readPendingSalesSubmission("t1", "le1", "u1"), null);
  });
});
