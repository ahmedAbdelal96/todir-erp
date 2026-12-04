import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const TENANT_ID = "00000000-0000-0000-0000-000000000000";
const LEGAL_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const BRANCH_ID = "bbbbbbbb-1111-2222-3333-444444444444";
const RUN_ID = "11111111-1111-1111-1111-111111111111";
const REC_ID = "22222222-2222-2222-2222-222222222222";
const PARTY_GUID = "party-atlas-trading";

const SCREENSHOT_DIR = path.resolve(process.cwd(), "../artifacts/tmp");

async function setupMockSession(page: Page, language: "ar" | "en" = "ar") {
  page.on("pageerror", (err) => console.error("PAGEERROR:", err.message, err.stack));
  page.on("console", (msg) => {
    if (msg.type() === "error") console.error("CONSOLE_ERROR:", msg.text());
  });
  await page.route("**/api/v1/auth/csrf", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ token: "mock-csrf-token" })
    });
  });

  await page.route("**/api/v1/session/context", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        authenticated: true,
        identityId: "00000000-0000-0000-0000-000000000001",
        tenantId: TENANT_ID,
        memberships: [{ id: "atlas", tenantId: TENANT_ID, displayName: "مجموعة أطلس الصناعية" }],
        context: {
          displayName: "مجموعة أطلس الصناعية",
          legalEntities: [
            {
              id: LEGAL_ENTITY_ID,
              legalEntityId: LEGAL_ENTITY_ID,
              code: "MAIN",
              name: "مجموعة أطلس الصناعية - المركز الرئيسي",
              countryCode: "EG",
              baseCurrencyCode: "EGP"
            }
          ],
          branches: [
            {
              id: BRANCH_ID,
              legalEntityId: LEGAL_ENTITY_ID,
              code: "CAI",
              name: "فرع القاهرة الكبرى"
            }
          ]
        }
      })
    });
  });

  await page.route("**/api/v1/authorization/check*", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ allowed: true })
    });
  });

  await page.route("**/api/v1/authorization/effective-access*", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        tenantId: TENANT_ID,
        membershipId: "atlas",
        legalEntityId: LEGAL_ENTITY_ID,
        branchId: BRANCH_ID,
        isSuper: false,
        permissions: [
          "sales.quotation.read",
          "sales.order.read",
          "sales.history.read",
          "analysis.catalog.read",
          "analysis.sales-intelligence.run.create",
          "analysis.sales-intelligence.run.cancel",
          "analysis.sales-intelligence.history.read",
          "analysis.sales-intelligence.result.read",
          "analysis.sales-intelligence.evidence.read",
          "analysis.sales-intelligence.recommendation.read",
          "analysis.sales-intelligence.recommendation.review"
        ],
        entitledModules: ["home", "sales", "analysis"],
        moduleStatuses: { home: "Active", sales: "Active", analysis: "Active" },
        version: "1"
      })
    });
  });

  await page.route("**/api/v1/authorization/permissions*", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([
        "sales.quotation.read",
        "sales.order.read",
        "sales.history.read",
        "analysis.catalog.read",
        "analysis.sales-intelligence.run.create",
        "analysis.sales-intelligence.run.cancel",
        "analysis.sales-intelligence.history.read",
        "analysis.sales-intelligence.result.read",
        "analysis.sales-intelligence.evidence.read",
        "analysis.sales-intelligence.recommendation.read",
        "analysis.sales-intelligence.recommendation.review"
      ])
    });
  });

  await page.route("**/api/v1/me/preferences", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        language,
        theme: "default",
        density: "comfortable",
        sidebarCollapsed: false
      })
    });
  });

  await page.route("**/api/v1/me/navigation-preferences/**", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
  });

  await page.route("**/api/v1/modules", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([{ id: "home" }, { id: "sales" }, { id: "analysis" }])
    });
  });

  await page.addInitScript(
    ({ entityId, lang }) => {
      window.localStorage.setItem("todir_active_legal_entity_id", entityId);
      window.localStorage.setItem("todir.ui.language", lang);
    },
    { entityId: LEGAL_ENTITY_ID, lang: language }
  );
}

test.describe("Sales Intelligence Isolated Workspace", () => {
  test("executes Arabic RTL lifecycle, multi-currency separation, partial warning, evidence drawer, review dialog, and mobile layout", async ({
    page
  }) => {
    await setupMockSession(page, "ar");

    let runStarted = false;
    let recStatus: "Open" | "Accepted" = "Open";
    let recNote: string | null = null;
    const seenIdempotencyKeys: string[] = [];

    await page.route("**/api/v1/analysis/definitions", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([
          {
            code: "sales-intelligence",
            version: 1,
            displayNameAr: "ذكاء المبيعات والنمو",
            displayNameEn: "Sales Intelligence & Growth",
            status: "Active"
          }
        ])
      });
    });

    await page.route("**/api/v1/analysis/runs?*", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ items: [], nextCursor: null })
      });
    });

    await page.route("**/api/v1/analysis/runs", async (route) => {
      if (route.request().method() === "POST") {
        const key = route.request().headers()["x-idempotency-key"] ?? route.request().headers()["idempotency-key"];
        if (key) seenIdempotencyKeys.push(key);

        // First attempt simulates uncertain 500 response; recovery retries with same Idempotency-Key
        if (!runStarted) {
          runStarted = true;
          await route.fulfill({
            status: 500,
            contentType: "application/json",
            body: JSON.stringify({ message: "Simulated transient network interruption" })
          });
          return;
        }

        await route.fulfill({
          status: 202,
          contentType: "application/json",
          body: JSON.stringify({ runId: RUN_ID, existing: true, status: "Completed" })
        });
      }
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: RUN_ID,
          code: "sales-intelligence",
          status: "Completed",
          legalEntityId: LEGAL_ENTITY_ID,
          requestedAt: "2026-03-31T10:00:00Z",
          completedAt: "2026-03-31T10:00:04Z",
          warnings: ["analysis.sales_unknown_legacy_origin_included"]
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/result`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          runId: RUN_ID,
          code: "sales-intelligence",
          definitionVersion: 1,
          cutoffDate: "2026-03-31",
          metrics: [],
          warnings: ["analysis.sales_unknown_legacy_origin_included"],
          sourceWatermark: "wm-1",
          publishedAt: "2026-03-31T10:00:04Z",
          sales: {
            currencySummaries: [
              {
                currency: "EGP",
                currentNetSales: "2200.00",
                previousNetSales: "2800.00",
                returns: "200.00",
                changeAmount: "-600.00",
                changePercent: "-21.43",
                currentGrossSales: "2500.00",
                previousGrossSales: "3000.00",
                currentDocumentCount: 12,
                previousDocumentCount: 15,
                currentDiscounts: "100.00",
                previousDiscounts: "50.00",
                currentReturnRate: "8.33",
                previousReturnRate: "4.00",
                previousReturns: "120.00",
                dataQuality: "PartialWithWarnings"
              },
              {
                currency: "SAR",
                currentNetSales: "15000.00",
                previousNetSales: "0.00",
                returns: "0.00",
                changeAmount: "15000.00",
                changePercent: null,
                currentGrossSales: "15000.00",
                previousGrossSales: "0.00",
                currentDocumentCount: 5,
                previousDocumentCount: 0,
                currentDiscounts: "0.00",
                previousDiscounts: "0.00",
                currentReturnRate: "0.00",
                previousReturnRate: null,
                previousReturns: "0.00",
                dataQuality: "Complete"
              }
            ],
            channels: [
              {
                channel: "Sales",
                currency: "EGP",
                netSales: "1500.00",
                saleCount: 8,
                returns: "200.00",
                discountAmount: "100.00",
                previousNetSales: "2000.00",
                changeAmount: "-500.00",
                changePercent: "-25.00",
                dataQuality: "Complete"
              },
              {
                channel: "UnknownLegacyOrigin",
                currency: "EGP",
                netSales: "700.00",
                saleCount: 4,
                returns: "0.00",
                discountAmount: "0.00",
                previousNetSales: "800.00",
                changeAmount: "-100.00",
                changePercent: "-12.50",
                dataQuality: "PartialWithWarnings"
              }
            ],
            dimensions: [
              {
                dimension: "customer",
                identity: `party:${PARTY_GUID}`,
                currency: "EGP",
                currentAmount: "1500.00",
                previousAmount: "2000.00",
                changeAmount: "-500.00",
                currentCount: 8,
                previousCount: 10,
                dataQuality: "Complete",
                currentShare: "68.18",
                previousShare: "71.43"
              }
            ],
            suppressedMetrics: [
              "sales.payment_mix_revenue",
              "sales.causation",
              "sales.unapproved_operational_policy"
            ],
            coverage: [
              {
                source: "invoicing",
                period: "Current",
                includedDocuments: 12,
                includedLines: 18,
                status: "PartialWithWarnings",
                warnings: ["analysis.sales_unknown_legacy_origin_included"],
                populationBoundaryProven: true,
                watermarkAvailable: true
              }
            ],
            dateBasis: "DocumentDate",
            currentFrom: "2026-03-01",
            currentToExclusive: "2026-04-01",
            comparisonFrom: "2026-01-29",
            comparisonToExclusive: "2026-03-01",
            diagnostics: [
              {
                code: "customer_hhi",
                currency: "EGP",
                value: "4650",
                dataQuality: "PartialWithWarnings",
                suppressionReason: "analysis.sales_source_incomplete"
              }
            ],
            performance: [
              {
                code: "net_sales",
                currency: "EGP",
                currentValue: "2200.00",
                previousValue: "2800.00",
                changeAmount: "-600.00",
                changePercent: "-21.43",
                currentDocumentCount: 12,
                previousDocumentCount: 15,
                dataQuality: "PartialWithWarnings"
              },
              {
                code: "average_transaction_value",
                currency: "SAR",
                currentValue: "3000.00",
                previousValue: null,
                changeAmount: null,
                changePercent: null,
                currentDocumentCount: 5,
                previousDocumentCount: 0,
                dataQuality: "Complete"
              }
            ],
            recommendationPolicyVersion: "v1"
          }
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/evidence*`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              evidenceType: "commercial_sale",
              sourceReference: "INV-2026-0101",
              dueDate: "2026-03-15",
              currency: "EGP",
              openAmount: "1500.00",
              explanation: "فاتورة مبيعات مكتملة في الفترة الحالية",
              sourceType: "invoice",
              sourceItemId: "doc-101",
              analysisPeriod: "Current"
            },
            {
              evidenceType: "commercial_sale",
              sourceReference: "INV-2026-0050",
              dueDate: "2026-02-10",
              currency: "EGP",
              openAmount: "2000.00",
              explanation: "فاتورة مبيعات مكتملة في فترة المقارنة",
              sourceType: "invoice",
              sourceItemId: "doc-050",
              analysisPeriod: "Comparison"
            }
          ],
          nextCursor: null
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/recommendations`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([
          {
            id: REC_ID,
            ruleCode: "SALES_DECLINE",
            priority: "High",
            currency: "EGP",
            amount: "-600.00",
            explanation: "تراجع صافي المبيعات بنسبة 21.43% بعملة EGP؛ راجع حركة الفترتين.",
            explanationEn: "Net sales declined by 21.43% in EGP; review comparable-period movement.",
            evidenceReferences: ["INV-2026-0101", "INV-2026-0050"],
            status: recStatus,
            version: 1,
          }
        ])
      });
    });

    await page.route(`**/api/v1/analysis/recommendations/${REC_ID}/review`, async (route) => {
      const body = JSON.parse(route.request().postData() || "{}");
      recStatus = body.decision;
      recNote = body.note ?? null;
      await route.fulfill({ status: 204, body: "" });
    });

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/sales/analysis/intelligence");

    await expect(page.getByTestId("sales-intelligence-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: "ذكاء المبيعات والنمو" })).toBeVisible();
    // Ensure isolated route is NOT leaked into production sidebar navigation
    await expect(page.locator("nav a[href='/sales/analysis/intelligence']")).toHaveCount(0);

    // No auto-run on load
    await expect(page.getByRole("tablist", { name: "ذكاء المبيعات والنمو" })).toHaveCount(0);

    // Trigger start -> 500 -> uncertain recovery banner -> retry with exact same Idempotency-Key
    await page.getByTestId("start-sales-analysis-btn").click();
    await expect(page.getByTestId("recover-sales-submission-btn")).toBeVisible();
    await page.getByTestId("recover-sales-submission-btn").click();

    expect(seenIdempotencyKeys.length).toBe(2);
    expect(seenIdempotencyKeys[0]).toBe(seenIdempotencyKeys[1]);

    // Reliability banner warns partial analysis
    const banner = page.getByRole("alert").filter({ hasText: "تحليل جزئي مع تحذيرات — لا يمثل كامل مبيعات الشركة" });
    await expect(banner).toBeVisible();

    // Multi-currency separation
    await expect(page.getByText("الملخص التنفيذي — EGP")).toBeVisible();
    await expect(page.getByText("الملخص التنفيذي — SAR")).toBeVisible();

    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
    await page.screenshot({
      path: path.join(SCREENSHOT_DIR, "sales-intelligence-ar-desktop.png"),
      fullPage: true
    });

    // Check Recommendations + Evidence Drawer + Review Dialog
    await page.getByRole("tab", { name: "التوصيات" }).click();
    await page.getByRole("button", { name: "فحص الأدلة" }).click();
    await expect(page.getByText("INV-2026-0101")).toBeVisible();
    await expect(page.getByText("INV-2026-0050")).toBeVisible();

    await page.getByTestId("drawer-review-recommendation-btn").click();
    await page.locator("#sales-rec-note").fill("تمت مراجعة الفواتير والاعتماد");
    await page.getByTestId("submit-sales-recommendation-review-btn").click();
    await expect(page.getByText("مقبولة")).toBeVisible();

    // Mobile viewport check
    await page.setViewportSize({ width: 390, height: 844 });
    await page.getByRole("tab", { name: "نظرة تنفيذية" }).click();
    await page.screenshot({
      path: path.join(SCREENSHOT_DIR, "sales-intelligence-ar-mobile.png"),
      fullPage: true
    });
  });

  test("renders English LTR and policy-disabled recommendations state", async ({ page }) => {
    await setupMockSession(page, "en");

    await page.route("**/api/v1/analysis/definitions", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([])
      });
    });

    await page.route("**/api/v1/analysis/runs?*", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              id: RUN_ID,
              code: "sales-intelligence",
              status: "Completed",
              legalEntityId: LEGAL_ENTITY_ID,
              requestedAt: "2026-03-31T10:00:00Z",
              completedAt: "2026-03-31T10:00:02Z",
              warnings: ["analysis.sales_recommendations_suppressed_policy_disabled"]
            }
          ],
          nextCursor: null
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: RUN_ID,
          code: "sales-intelligence",
          status: "Completed",
          legalEntityId: LEGAL_ENTITY_ID,
          requestedAt: "2026-03-31T10:00:00Z",
          completedAt: "2026-03-31T10:00:02Z",
          warnings: ["analysis.sales_recommendations_suppressed_policy_disabled"]
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/result`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          runId: RUN_ID,
          code: "sales-intelligence",
          definitionVersion: 1,
          cutoffDate: "2026-03-31",
          metrics: [],
          warnings: ["analysis.sales_recommendations_suppressed_policy_disabled"],
          sourceWatermark: "wm-1",
          publishedAt: "2026-03-31T10:00:02Z",
          sales: {
            currencySummaries: [],
            channels: [],
            dimensions: [],
            suppressedMetrics: ["sales.causation"],
            coverage: [
              {
                source: "invoicing",
                period: "Current",
                includedDocuments: 0,
                includedLines: 0,
                status: "NotReady",
                warnings: [],
                populationBoundaryProven: false,
                watermarkAvailable: false
              }
            ],
            dateBasis: "PostingDate",
            currentFrom: "2026-03-01",
            currentToExclusive: "2026-04-01",
            comparisonFrom: "2026-01-29",
            comparisonToExclusive: "2026-03-01",
            recommendationPolicyVersion: "disabled"
          }
        })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/evidence*`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ items: [], nextCursor: null })
      });
    });

    await page.route(`**/api/v1/analysis/runs/${RUN_ID}/recommendations`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([])
      });
    });

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/sales/analysis/intelligence?runId=${RUN_ID}`);

    await expect(page.getByRole("heading", { name: "Sales Intelligence & Growth" })).toBeVisible();
    await expect(page.getByRole("alert").filter({ hasText: "Sources Not Ready" })).toBeVisible();

    await page.getByRole("tab", { name: "Recommendations" }).click();
    await expect(page.getByText("Recommendations Disabled by Policy")).toBeVisible();

    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
    await page.screenshot({
      path: path.join(SCREENSHOT_DIR, "sales-intelligence-en-desktop.png"),
      fullPage: true
    });
  });
});
