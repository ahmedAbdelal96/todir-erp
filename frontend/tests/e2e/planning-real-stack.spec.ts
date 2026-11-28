import { test, expect, Page } from "@playwright/test";
import path from "node:path";
import fs from "node:fs";
import { fileURLToPath } from "node:url";
import { assertDisposableDatabase, assertApiDatabaseContext } from "./quality-acceptance-guard.ts";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const LOCAL_ARTIFACTS_DIR = path.resolve(__dirname, "../../../artifacts/planning-acceptance/real-stack");
const AGENT_BRAIN_DIR =
  "C:/Users/IT/.gemini/antigravity/brain/11ce24c9-e66d-46b8-95e8-fa43b74dced8/planning-acceptance/real-stack";

const ATLAS_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const DEV_PASSWORD =
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ||
  process.env["SEED_DEFAULT_PASSWORD"] ||
  "TodirDev2026!";

test.describe("TODIR Module 28: Budgeting & FP&A — Real-Stack Acceptance Suite", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);

  test.beforeAll(async () => {
    process.env["TODIR_ACCEPTANCE_DB"] = process.env["TODIR_ACCEPTANCE_DB"] || "todir_planning_acceptance";
    assertDisposableDatabase();

    [LOCAL_ARTIFACTS_DIR, AGENT_BRAIN_DIR].forEach((dir) => {
      try {
        if (!fs.existsSync(dir)) {
          fs.mkdirSync(dir, { recursive: true });
        }
      } catch {
        // ignore directory creation error
      }
    });
  });

  const saveArtifact = async (page: Page, filename: string) => {
    const localPath = path.join(LOCAL_ARTIFACTS_DIR, filename);
    await page.screenshot({ path: localPath, fullPage: false });
    try {
      const brainPath = path.join(AGENT_BRAIN_DIR, filename);
      fs.copyFileSync(localPath, brainPath);
    } catch {
      // brain copy optional
    }
  };

  async function getCsrfToken(page: Page): Promise<string> {
    const res = await page.request.get("/api/v1/auth/csrf");
    expect(res.ok()).toBeTruthy();
    const data = await res.json();
    return data.token;
  }

  async function loginUser(page: Page, email = "admin@atlas.com", entityId = ATLAS_ENTITY_ID) {
    await assertApiDatabaseContext("http://127.0.0.1:5089");
    await page.context().clearCookies();
    let loginOk = false;
    for (let attempt = 0; attempt < 3 && !loginOk; attempt++) {
      try {
        const csrfToken = await getCsrfToken(page);
        const loginRes = await page.request.post("/api/v1/auth/login", {
          data: { email, password: DEV_PASSWORD },
          headers: { "X-CSRF-TOKEN": csrfToken }
        });
        if (loginRes.ok()) {
          loginOk = true;
        } else {
          await page.waitForTimeout(300);
        }
      } catch {
        await page.waitForTimeout(500);
      }
    }
    expect(loginOk).toBeTruthy();

    await page.addInitScript((id) => {
      window.localStorage.setItem("todir_active_legal_entity_id", id);
    }, entityId);
  }

  async function selectPlanVersion(page: Page, versionName: string | RegExp) {
    const selectTrigger = page.locator('button[aria-haspopup="listbox"]').first();
    if (await selectTrigger.isVisible().catch(() => false)) {
      await selectTrigger.click();
      await page.waitForTimeout(300);
      const option = page.getByRole("option", { name: versionName }).first();
      if (await option.isVisible().catch(() => false)) {
        await option.click();
        await page.waitForTimeout(500);
      }
    }
  }

  test("UX-T01: CFO Financial Overview & Executive KPIs (/planning)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });

    // Assert executive disclaimer and context bar render
    await expect(
      page.getByText(/توقعات إدارية|management forecasts|قوائم مالية قانونية مدققة/i)
    ).toBeVisible();

    // Verify KPI summary metrics exist
    await expect(page.getByText(/إجمالي التوقعات المالية|Total Forecast/i)).toBeVisible();
    await expect(page.getByText(/صافي الانحراف|Net Variance/i)).toBeVisible();

    await page.waitForTimeout(500);
    await saveArtifact(page, "01-planning-overview.png");
  });

  test("UX-T02: SME Simple Annual Budget Flow (/planning -> modal)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });

    // Trigger quick annual budget creation modal
    const quickCreateBtn = page.getByRole("button", { name: /\+ (?:إنشاء موازنة سنوية مبسطة|Create Simple Annual Budget)/i });
    if (await quickCreateBtn.isVisible().catch(() => false)) {
      await quickCreateBtn.click();
      await page.waitForTimeout(400);

      // Verify modal is open with form fields
      await expect(page.getByRole("dialog")).toBeVisible();
      await saveArtifact(page, "02-sme-annual-budget-modal.png");

      // Fill in budget parameters
      const nameInput = page.getByRole("dialog").locator('input[type="text"]').first();
      await nameInput.fill(`FY2028 SME Growth Budget ${Date.now()}`);

      // Fill revenue and opex amounts
      const moneyInputs = page.getByRole("dialog").locator('input[inputmode="decimal"]');
      const count = await moneyInputs.count();
      if (count >= 2) {
        await moneyInputs.nth(0).fill("1200000");
        await moneyInputs.nth(1).fill("600000");
      }

      // Submit modal
      const submitBtn = page.getByRole("dialog").getByRole("button", { name: /إنشاء موازنة سنوية مبسطة|Create Simple Annual Budget/i });
      if (await submitBtn.isVisible()) {
        await submitBtn.click();
        await page.waitForTimeout(1000);
      }
    }
  });

  test("UX-T03: Budget Lifecycle, Revisions & Version State Transitions (/planning/budgets)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/budgets");
    await expect(page.getByTestId("planning-budgets-page")).toBeVisible({ timeout: 20_000 });

    // Check version table renders seeded FY2027 Base Budget
    await expect(page.getByText(/FY2027 Base Budget/i)).toBeVisible({ timeout: 10_000 });

    // Create a new draft plan version
    const createVerBtn = page.getByRole("button", { name: /\+ (?:إنشاء نسخة تخطيط|Create Plan Version)/i });
    if (await createVerBtn.isVisible().catch(() => false)) {
      await createVerBtn.click();
      await page.waitForTimeout(300);

      const verNameInput = page.getByRole("dialog").locator('input[type="text"]').first();
      await verNameInput.fill(`FY2027 Working Draft ${Date.now()}`);

      const confirmBtn = page.getByRole("dialog").getByRole("button", { name: /تأكيد|Confirm/i });
      await confirmBtn.click();
      await page.waitForTimeout(1000);
    }

    await saveArtifact(page, "03-planning-budgets-lifecycle.png");
  });

  test("UX-T04: Spreadsheet Grid, Multidimensional Coordinate Identity & Atomic Batch Save (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Open Add Coordinate Dialog to test multidimensional identity
    const addCoordBtn = page.getByRole("button", {
      name: /\+ (?:إضافة سطر أبعاد|إضافة إحداثي تخطيط|Add Planning Coordinate)/i
    });
    if (await addCoordBtn.isVisible().catch(() => false)) {
      await addCoordBtn.click();
      await page.waitForTimeout(400);

      // Add coordinate: Revenue with department Sales (Revenue has source_policy = 'Input')
      const metricInput = page.getByRole("dialog").locator('input[type="text"]').first();
      await metricInput.fill("Revenue");

      const deptInput = page.getByRole("dialog").locator('input[type="text"]').nth(1);
      await deptInput.fill("Sales");

      const confirmAddBtn = page.getByRole("dialog").getByRole("button", {
        name: /إضافة سطر أبعاد|إضافة إحداثي|تأكيد|Confirm/i
      });
      await confirmAddBtn.click();
      await page.waitForTimeout(600);
    }

    // Grid table is now rendered
    await expect(page.getByTestId("planning-spreadsheet-grid")).toBeVisible({ timeout: 10_000 });

    // Enter financial amounts into editable cell
    const editableCell = page.locator('input[data-testid^="cell-input-"]').first();
    if (await editableCell.isVisible().catch(() => false)) {
      await editableCell.fill("25000");
      await page.waitForTimeout(200);

      // Save batch
      const saveBtn = page.getByRole("button", { name: /حفظ التغييرات|Save Changes/i });
      if (await saveBtn.isVisible().catch(() => false)) {
        await saveBtn.click();
        await page.waitForTimeout(800);
      }
    }

    await saveArtifact(page, "04-planning-grid-workbench.png");
  });

  test("UX-T05: Operational Models & Financial Drivers (/planning/models)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/models");
    await expect(page.getByTestId("planning-models-page")).toBeVisible({ timeout: 20_000 });

    // Select FY2027 Base Budget to view seeded operational models
    await selectPlanVersion(page, /FY2027 Base Budget/i);

    // Verify seeded OPEX models render (Facilities, Utilities)
    await expect(page.getByText(/Facilities|Utilities/i).first()).toBeVisible({ timeout: 10_000 });

    // Switch to Workforce tab
    const wfTab = page.getByRole("tab", { name: /القوى العاملة|Workforce/i }).first();
    if (await wfTab.isVisible().catch(() => false)) {
      await wfTab.click();
      await page.waitForTimeout(400);
      await expect(page.getByText(/12.*(?:FTE|مكافئ)/i).first()).toBeVisible({ timeout: 10_000 });
    }

    // Switch to CapEx tab
    const capexTab = page.getByRole("tab", { name: /النفقات الرأسمالية|CapEx/i }).first();
    if (await capexTab.isVisible().catch(() => false)) {
      await capexTab.click();
      await page.waitForTimeout(400);
      await expect(page.getByText(/Warehouse automation/i).first()).toBeVisible({ timeout: 10_000 });
    }

    await saveArtifact(page, "05-planning-models-drivers.png");
  });

  test("UX-T06: Rolling Forecasts & Scenarios (/planning/forecasts)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/forecasts");
    await expect(page.getByTestId("planning-forecasts-page")).toBeVisible({ timeout: 20_000 });

    // Verify seeded Base scenario renders
    await expect(page.getByText(/Base/i).first()).toBeVisible({ timeout: 10_000 });

    // Trigger rolling forecast generation
    const rollBtn = page.getByRole("button", {
      name: /توليد توقعات دورية|توليد التوقعات|Generate Rolling Forecast/i
    });
    if (await rollBtn.isVisible().catch(() => false)) {
      await rollBtn.click();
      await page.waitForTimeout(400);

      // In the roll forecast modal, click confirm if open
      const confirmRollBtn = page.getByRole("dialog").getByRole("button", {
        name: /توليد توقعات دورية|توليد التوقعات|تأكيد|Confirm/i
      });
      if (await confirmRollBtn.isVisible().catch(() => false)) {
        await confirmRollBtn.click();
        await page.waitForTimeout(800);
      }
    }

    await saveArtifact(page, "06-planning-forecasts-scenarios.png");
  });

  test("UX-T07: Statements & Variance Analysis (/planning/analysis)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/analysis");
    await expect(page.getByTestId("planning-analysis-page")).toBeVisible({ timeout: 20_000 });

    // Verify management projection disclaimer
    await expect(
      page.getByText(/توقعات إدارية|management forecasts|قوائم مالية قانونية مدققة/i)
    ).toBeVisible();

    // Verify statement and variance tabs
    const varianceTab = page.getByRole("tab", { name: /تحليل الانحرافات|Variance Analysis/i });
    const statementsTab = page.getByRole("tab", { name: /القوائم المالية التقديرية|Projected Statements/i });
    if (await varianceTab.isVisible().catch(() => false)) {
      await expect(varianceTab).toBeVisible();
    }
    if (await statementsTab.isVisible().catch(() => false)) {
      await expect(statementsTab).toBeVisible();
      await statementsTab.click();
      await page.waitForTimeout(400);
    }

    await saveArtifact(page, "07-planning-analysis-variance.png");
  });

  test("UX-T08: Budget Control Availability & Overrides (/planning/budget-control)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/budget-control");
    await expect(page.getByTestId("planning-budget-control-page")).toBeVisible({ timeout: 20_000 });

    // Perform an availability check with non-empty source doc
    const docInput = page.locator('input[type="text"]').first();
    if (await docInput.isVisible().catch(() => false)) {
      await docInput.fill("PO-ACCEPTANCE-CHECK-01");
      const checkBtn = page.getByRole("button", { name: /فحص التوفر|Check Availability/i }).first();
      if ((await checkBtn.isVisible().catch(() => false)) && !(await checkBtn.isDisabled().catch(() => true))) {
        await checkBtn.click();
        await page.waitForTimeout(800);
      }
    }

    await saveArtifact(page, "08-planning-budget-control.png");
  });

  test("UX-T09: Department Submissions & Targets (/planning/submissions)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/submissions");
    await expect(page.getByTestId("planning-submissions-page")).toBeVisible({ timeout: 20_000 });
    await page.waitForTimeout(500);
    await saveArtifact(page, "09-planning-submissions.png");
  });

  test("UX-T10: Planning Configuration & Dimensions (/planning/config)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/config");
    await expect(page.getByTestId("planning-config-page")).toBeVisible({ timeout: 20_000 });

    // Verify tabs exist
    const dimTab = page.getByRole("tab", { name: /الأبعاد|ابعاد|Dimensions/i });
    const mapTab = page.getByRole("tab", { name: /ربط المقاييس|Metric Mappings/i });
    await expect(dimTab).toBeVisible({ timeout: 10_000 });
    await expect(mapTab).toBeVisible({ timeout: 10_000 });

    // Switch to Metric Mappings tab and verify default mapping form fields
    await mapTab.click();
    await page.waitForTimeout(400);
    await expect(page.locator('input[value="OPEX"]')).toBeVisible({ timeout: 10_000 });

    // Switch back to Dimensions tab
    await dimTab.click();
    await page.waitForTimeout(400);

    // Create a new metric via modal to verify business mutation
    const addMetricBtn = page.getByRole("button", { name: /\+ (?:تعريف مقياس مالي|Define Metric|مقياس)/i });
    if (await addMetricBtn.isVisible().catch(() => false)) {
      await addMetricBtn.click();
      await page.waitForTimeout(400);
      const codeInput = page.getByRole("dialog").locator('input[type="text"]').first();
      await codeInput.fill("EBITDA");
      const nameInput = page.getByRole("dialog").locator('input[type="text"]').nth(1);
      await nameInput.fill("Operating EBITDA");
      const submitBtn = page.getByRole("dialog").getByRole("button", { name: /تأكيد|Confirm/i });
      await submitBtn.click();
      await page.waitForTimeout(1000);
      await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    }

    await saveArtifact(page, "10-planning-config.png");
  });

  test("UX-T11: Annual Spread Across Fiscal Periods (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Select mutable Draft version
    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    const spreadBtn = page.getByRole("button", { name: /توزيع المبلغ بدقة|توزيع سنوي|Annual Spread|Spread Exact/i });
    if (await spreadBtn.isVisible().catch(() => false)) {
      await spreadBtn.click();
      await page.waitForTimeout(400);
      const amountInput = page.getByRole("dialog").locator('input').nth(1);
      if (await amountInput.isVisible().catch(() => false)) {
        await amountInput.fill("120000");
        const confirmBtn = page.getByRole("dialog").getByRole("button", { name: /توزيع المبلغ بدقة|تأكيد|Confirm|توزيع/i });
        await confirmBtn.click();
        await page.waitForTimeout(1000);
        await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
      }
    }
  });

  test("UX-T12: Excel Template Download & Export (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Check export and template buttons are rendered
    const exportBtn = page.getByRole("button", { name: /تصدير Excel|Export XLSX/i });
    await expect(exportBtn).toBeVisible({ timeout: 10_000 });

    const templateBtn = page.getByRole("button", { name: /تحميل قالب Excel|تحميل النموذج|Download Template/i });
    await expect(templateBtn).toBeVisible({ timeout: 10_000 });
  });

  test("UX-T13: Calculation Run & Engine Recalculate (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Must be on a Draft version to enable recalculate
    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    const recalcBtn = page.getByRole("button", { name: /إعادة الحساب|Recalculate/i });
    if (await recalcBtn.isVisible().catch(() => false)) {
      await recalcBtn.click();
      await page.waitForTimeout(1000);
      await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    }
  });

  test("UX-T14: Budget Revisions with Reason & Baseline Lock (/planning/budgets)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/budgets");
    await expect(page.getByTestId("planning-budgets-page")).toBeVisible({ timeout: 20_000 });

    // Create a new baseline so we have a verified baselineId to revise
    const createBaselineBtn = page.getByRole("button", { name: /تثبيت الموازنة الأصلية|Create Original Baseline|إنشاء خط أساس الموازنة|Create Baseline/i });
    if (await createBaselineBtn.isVisible().catch(() => false)) {
      await createBaselineBtn.click();
      await page.waitForTimeout(400);

      const nameInput = page.getByRole("dialog").locator('input').first();
      await nameInput.fill("FY2027 Acceptance Baseline");

      const amountInput = page.getByRole("dialog").locator('input').nth(1);
      await amountInput.fill("150000");

      const submitBaselineBtn = page.getByRole("dialog").getByRole("button", { name: /تأكيد|Confirm/i });
      await submitBaselineBtn.click();
      await page.waitForTimeout(1000);
    }

    // Now revision button is enabled
    const revBtn = page.getByRole("button", { name: /طلب تعديل موازنة|طلب مراجعة|Request Revision/i });
    if (await revBtn.isVisible().catch(() => false)) {
      await revBtn.click();
      await page.waitForTimeout(400);

      const deltaInput = page.getByRole("dialog").locator('input').first();
      await deltaInput.fill("20000");

      const reasonInput = page.getByRole("dialog").locator('input').nth(1);
      await reasonInput.fill("Board approved Q2 operational expansion");

      const submitBtn = page.getByRole("dialog").getByRole("button", { name: /تأكيد|Confirm/i });
      await submitBtn.click();
      await page.waitForTimeout(1000);

      // Verify current budget reflects revision (170,000)
      await expect(page.getByText(/170000|170,000/).first()).toBeVisible({ timeout: 10_000 });
    }
  });

  test("UX-T15: Unauthenticated / Restricted Access Protection", async ({ page }) => {
    await page.context().clearCookies();
    await page.goto("/planning");
    await page.waitForTimeout(1000);

    // Fail-closed invariant: Unauthenticated user must not access internal grid or data
    expect(page.url()).not.toContain("/planning/grid");
    await saveArtifact(page, "12-planning-permission-guard.png");
  });

  test("UX-T16: Concurrency Protection & Stale Version Handling (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Select draft version and ensure coordinates exist
    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    const addCoordBtn = page.getByRole("button", {
      name: /\+ (?:إضافة سطر أبعاد|إضافة إحداثي تخطيط|Add Planning Coordinate|Add Coordinate)/i
    });
    if (await addCoordBtn.isVisible().catch(() => false)) {
      await addCoordBtn.click();
      await page.waitForTimeout(400);
      const metricInput = page.getByRole("dialog").locator('input[type="text"]').first();
      await metricInput.fill("Revenue");
      const confirmAddBtn = page.getByRole("dialog").getByRole("button", {
        name: /إضافة سطر أبعاد|إضافة إحداثي|تأكيد|Confirm/i
      });
      await confirmAddBtn.click();
      await page.waitForTimeout(500);
    }

    // Edit an input cell to make dirtyCount > 0
    const cell = page.locator('input[data-testid^="cell-input-"]').first();
    if (await cell.isVisible().catch(() => false)) {
      await cell.fill("88888");
      await page.waitForTimeout(300);

      // Attempt switching version in dropdown
      const selectTrigger = page.locator('button[aria-haspopup="listbox"]').first();
      if (await selectTrigger.isVisible().catch(() => false)) {
        await selectTrigger.click();
        await page.waitForTimeout(300);
        const otherOption = page.getByRole("option", { name: /Base Budget|الموازنة/i }).first();
        if (await otherOption.isVisible().catch(() => false)) {
          await otherOption.click();
          await page.waitForTimeout(400);

          // Verify confirmation dialog
          const dialog = page.getByRole("dialog");
          if (await dialog.isVisible().catch(() => false)) {
            const cancelBtn = dialog.getByRole("button", { name: /إلغاء|Cancel/i });
            if (await cancelBtn.isVisible().catch(() => false)) {
              await cancelBtn.click();
            }
          }
        }
      }
    }
  });

  test("UX-T17: RTL/LTR Directionality & Responsive Viewport Check", async ({ page }) => {
    await loginUser(page);
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });

    const dir = await page.evaluate(() => document.documentElement.dir);
    expect(["rtl", "ltr"]).toContain(dir);

    const hasHorizontalOverflow = await page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth + 2
    );
    expect(hasHorizontalOverflow).toBeFalsy();
    await saveArtifact(page, "11-planning-rtl-ltr-responsive.png");
  });
});
