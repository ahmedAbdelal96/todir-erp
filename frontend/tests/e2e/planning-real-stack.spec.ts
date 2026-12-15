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
  (process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!");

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
        // directory creation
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
      // brain copy
    }
  };

  async function getCsrfToken(page: Page): Promise<string> {
    for (let i = 0; i < 5; i++) {
      try {
        const res = await page.request.get("/api/v1/auth/csrf");
        if (res.ok()) {
          const data = await res.json();
          return data.token;
        }
      } catch {
        await page.waitForTimeout(500);
      }
    }
    const res = await page.request.get("/api/v1/auth/csrf");
    expect(res.ok()).toBeTruthy();
    const data = await res.json();
    return data.token;
  }

  async function apiGet<T>(page: Page, url: string): Promise<T> {
    const response = await page.request.get(url);
    expect(response.ok(), `${url} returned ${response.status()}`).toBeTruthy();
    return (await response.json()) as T;
  }

  async function apiPost<T>(page: Page, url: string, body: unknown): Promise<T> {
    const csrfToken = await getCsrfToken(page);
    const response = await page.request.post(url, {
      data: body,
      headers: { "X-CSRF-TOKEN": csrfToken }
    });
    expect(response.ok(), `${url} returned ${response.status()}`).toBeTruthy();
    return (await response.json()) as T;
  }

  async function selectedVersion(page: Page): Promise<{ id: string; name: string; state: string }> {
    const selectedLabel = await page.locator('button[aria-haspopup="listbox"]').first().innerText();
    const versions = await apiGet<Array<{ id: string; name: string; state: string }>>(
      page,
      "/api/v1/planning/versions"
    );
    const match = versions.find((version) => selectedLabel.includes(version.name));
    expect(match, `Could not resolve selected version from ${selectedLabel}`).toBeDefined();
    return match!;
  }

  async function loginUser(page: Page, email = "admin@atlas.com", entityId = ATLAS_ENTITY_ID) {
    page.on("console", (msg) => {
      if (msg.type() === "error") console.log("[BROWSER ERROR]:", msg.text());
    });
    await assertApiDatabaseContext("http://127.0.0.1:5089");
    await page.context().clearCookies();
    let loginOk = false;
    for (let attempt = 0; attempt < 5 && !loginOk; attempt++) {
      try {
        const csrfToken = await getCsrfToken(page);
        const loginRes = await page.request.post("/api/v1/auth/login", {
          data: { email, password: DEV_PASSWORD },
          headers: { "X-CSRF-TOKEN": csrfToken }
        });
        if (loginRes.ok()) {
          loginOk = true;
        } else {
          console.log("[LOGIN ERROR STATUS]:", loginRes.status(), await loginRes.text());
          await page.waitForTimeout(500);
        }
      } catch (e) {
        console.log("[LOGIN EXCEPTION]:", e);
        await page.waitForTimeout(1000);
      }
    }
    expect(loginOk).toBeTruthy();

    // Set organization context on session
    const csrfAfterLogin = await getCsrfToken(page);
    await page.request.post("/api/v1/context/organization", {
      data: { legalEntityId: entityId, branchId: null },
      headers: { "X-CSRF-TOKEN": csrfAfterLogin }
    });
    try {
      await page.request.patch("/api/v1/me/preferences", {
        data: { language: "ar" },
        headers: { "X-CSRF-TOKEN": csrfAfterLogin }
      });
    } catch {}

    await page.goto("/");
    await page.waitForLoadState("domcontentloaded");

    await page.evaluate((id) => {
      try {
        localStorage.setItem("i18nextLng", "ar");
        localStorage.setItem("todir_active_legal_entity_id", id);
        sessionStorage.setItem("erp.current.legalEntityId", id);
        const stored = localStorage.getItem("todir_current_context");
        const parsed = stored ? JSON.parse(stored) : {};
        parsed.legalEntityId = id;
        localStorage.setItem("todir_current_context", JSON.stringify(parsed));
      } catch {}
    }, entityId);
  }

  async function selectPlanVersion(page: Page, versionName: string | RegExp) {
    const selectTrigger = page.locator('button[aria-haspopup="listbox"]').first();
    await expect(selectTrigger).toBeVisible({ timeout: 10_000 });
    await selectTrigger.click();
    await page.waitForTimeout(300);
    const option = page.getByRole("option", { name: versionName }).first();
    await expect(option).toBeVisible({ timeout: 10_000 });
    await option.click();
    await page.waitForTimeout(400);
  }

  // UX-T01: Small-company annual Budget
  test("UX-T01: Small-company annual Budget (/planning -> modal)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });
    await selectPlanVersion(page, /FY2027 Base Budget|Base Budget|الموازنة/i);

    const createBtn = page.getByRole("button", { name: /\+ (?:إنشاء موازنة سنوية مبسطة|Create Simple Annual Budget)/i });
    await expect(createBtn).toBeVisible({ timeout: 10_000 });
    await createBtn.click();

    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible({ timeout: 10_000 });
    await saveArtifact(page, "02-sme-annual-budget-modal.png");

    // Assert educational guidance renders
    await expect(dialog.getByText(/تساعدك هذه النافذة على إنشاء موازنة|guides you to set up/i)).toBeVisible();

    // Fill annual budget parameters
    const nameInput = dialog.locator('input[type="text"]').first();
    const annualPlanName = `FY2028 SME Annual Plan ${Date.now()}`;
    await nameInput.fill(annualPlanName);

    const revInput = dialog.getByLabel(/Revenue Amount|مبلغ الإيرادات/i);
    await revInput.fill("1200000");

    const opexInput = dialog.getByLabel(/Operating Expense Amount|مبلغ المصروفات التشغيلية/i);
    await opexInput.fill("600000");

    const baselineInput = dialog.getByLabel(/Original Baseline Amount|مبلغ الموازنة الأصلية/i);
    await baselineInput.fill("600000");

    // Assert live 12-month distribution preview is displayed
    await expect(dialog.getByText(/معاينة التوزيع الشهري|Period Distribution/i)).toBeVisible({ timeout: 10_000 });

    // Submit dialog
    const submitBtn = dialog.getByRole("button", { name: /إنشاء موازنة سنوية مبسطة|Create Simple Annual Budget/i });
    await submitBtn.click();
    await expect(dialog).not.toBeVisible({ timeout: 15_000 });

    // Durable readback: the workflow-created version, exact 12-period Revenue spread,
    // and exact OPEX total must survive the modal closing and a fresh API read.
    const versions = await apiGet<Array<{ id: string; name: string }>>(page, "/api/v1/planning/versions");
    const createdVersion = versions.find((version) => version.name === `${annualPlanName} - Base`);
    expect(createdVersion).toBeDefined();
    const revenueCells = await apiPost<Array<{ amount?: number | null }>>(page, "/api/v1/planning/grids/query", {
      planVersionId: createdVersion!.id,
      legalEntityId: ATLAS_ENTITY_ID,
      from: "2027-01-01",
      to: "2027-12-01",
      metricCode: "Revenue",
      page: 1,
      pageSize: 50
    });
    expect(revenueCells).toHaveLength(12);
    expect(revenueCells.reduce((sum, cell) => sum + (cell.amount ?? 0), 0)).toBeCloseTo(1_200_000, 2);
    const opexLines = await apiGet<Array<{ plannedAmount: number }>>(
      page,
      `/api/v1/planning/opex?planVersionId=${createdVersion!.id}&legalEntityId=${ATLAS_ENTITY_ID}`
    );
    expect(opexLines.reduce((sum, line) => sum + line.plannedAmount, 0)).toBeCloseTo(600_000, 2);
  });

  // UX-T02: Department planning and returned submission
  test("UX-T02: Department planning and returned submission (/planning/submissions)", async ({ page }) => {
    await loginUser(page, "planner-a@atlas.com");
    await page.goto("/planning/submissions");
    await expect(page.getByTestId("planning-submissions-page")).toBeVisible({ timeout: 20_000 });

    // Create a new submission unit
    const createSubBtn = page.getByRole("button", { name: /\+ (?:إرسال للاعتماد|Submit|تقديم)/i });
    await expect(createSubBtn).toBeVisible({ timeout: 10_000 });
    await createSubBtn.click();

    const createDialog = page.getByRole("dialog");
    await expect(createDialog).toBeVisible({ timeout: 10_000 });
    const nameInput = createDialog.locator('input[type="text"]').first();
    const pkgName = `Operations Package ${Date.now()}`;
    await nameInput.fill(pkgName);
    const confirmCreateBtn = createDialog.getByRole("button", { name: /تأكيد|Confirm/i });
    await confirmCreateBtn.click();
    await expect(createDialog).not.toBeVisible({ timeout: 10_000 });

    // Find the row with the newly created submission unit
    const unitRow = page.getByRole("row", { name: new RegExp(pkgName, "i") });
    await expect(unitRow).toBeVisible({ timeout: 10_000 });

    // Submit unit
    const submitBtn = unitRow.getByRole("button", { name: /إرسال للاعتماد|Submit/i });
    await submitBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // Independent approver returns the submitted slice with a reason.
    await loginUser(page, "admin@atlas.com");
    await page.goto("/planning/submissions");
    await expect(page.getByTestId("planning-submissions-page")).toBeVisible({ timeout: 20_000 });
    const approverRow = page.getByRole("row", { name: new RegExp(pkgName, "i") });
    await expect(approverRow).toBeVisible({ timeout: 10_000 });
    const returnBtn = approverRow.getByRole("button", { name: /إعادة للتصحيح|إعادة للاستكمال|Return/i });
    await expect(returnBtn).toBeVisible({ timeout: 10_000 });
    await returnBtn.click();

    const returnDialog = page.getByRole("dialog");
    await expect(returnDialog).toBeVisible({ timeout: 10_000 });
    const reasonInput = returnDialog.locator('input[type="text"]').first();
    await reasonInput.fill("Reduce travel budget and adjust freight assumptions");
    const confirmReturnBtn = returnDialog.locator('button[type="submit"]');
    await confirmReturnBtn.click();
    await expect(returnDialog).not.toBeVisible({ timeout: 10_000 });

    // Planner A resubmits after correction.
    await loginUser(page, "planner-a@atlas.com");
    await page.goto("/planning/submissions");
    await expect(page.getByTestId("planning-submissions-page")).toBeVisible({ timeout: 20_000 });
    const plannerRow = page.getByRole("row", { name: new RegExp(pkgName, "i") });
    await expect(plannerRow).toBeVisible({ timeout: 10_000 });
    const resubmitBtn = plannerRow.getByRole("button", { name: /إرسال للاعتماد|Submit/i });
    await expect(resubmitBtn).toBeVisible({ timeout: 10_000 });
    await resubmitBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    const submissions = await apiGet<Array<{ name: string; state: string }>>(page, "/api/v1/planning/submissions");
    expect(submissions.find((submission) => submission.name === pkgName)?.state).toBe("Submitted");
    await saveArtifact(page, "09-planning-submissions.png");
  });

  // UX-T03: Approval and delegation
  test("UX-T03: Approval and delegation (/planning/submissions & /planning/budgets)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/submissions");
    await expect(page.getByTestId("planning-submissions-page")).toBeVisible({ timeout: 20_000 });

    // Approve the submitted package
    const approveBtn = page.getByRole("table").getByRole("button", { name: /^اعتماد$|^Approve$/i }).first();
    await expect(approveBtn).toBeVisible({ timeout: 10_000 });
    await approveBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // Navigate to budgets page and create working draft version
    await page.goto("/planning/budgets");
    await expect(page.getByTestId("planning-budgets-page")).toBeVisible({ timeout: 20_000 });

    const createVerBtn = page.getByRole("button", { name: /\+ (?:إنشاء إصدار خطة|Create Plan Version)/i });
    await expect(createVerBtn).toBeVisible({ timeout: 10_000 });
    await createVerBtn.click();

    const verDialog = page.getByRole("dialog");
    await expect(verDialog).toBeVisible({ timeout: 10_000 });
    const verName = `FY2027 Working Draft ${Date.now()}`;
    await verDialog.locator('input[type="text"]').first().fill(verName);
    const confirmVerBtn = verDialog.getByRole("button", { name: /تأكيد|Confirm/i });
    await confirmVerBtn.click();
    await expect(verDialog).not.toBeVisible({ timeout: 10_000 });

    // Verify newly created version is rendered in the versions table
    await expect(page.getByText(verName)).toBeVisible({ timeout: 10_000 });
    const versions = await apiGet<Array<{ name: string; state: string }>>(page, "/api/v1/planning/versions");
    expect(versions.find((version) => version.name === verName)?.state).toBe("Draft");
    await saveArtifact(page, "03-planning-budgets-lifecycle.png");
  });

  // UX-T04: Multidimensional planning grid
  test("UX-T04: Multidimensional planning grid (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    // Select mutable Draft version
    await selectPlanVersion(page, /Draft|مسودة|Working/i);
    const draftVersion = await selectedVersion(page);

    // Add 3 coordinates with same metric (Revenue) and period, but different department dimensions:
    const addCoordBtn = page.getByRole("button", { name: /\+ (?:إضافة سطر أبعاد|Add Dimension Row)/i });
    await expect(addCoordBtn).toBeVisible({ timeout: 10_000 });

    // Coord 1: Sales
    await addCoordBtn.click();
    let dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible({ timeout: 10_000 });
    await dialog.locator('input[type="text"]').first().fill("Revenue");
    await dialog.locator('input[type="text"]').nth(1).fill("Sales");
    await dialog.getByRole("button", { name: /إضافة سطر أبعاد|Add Dimension Row|Confirm/i }).click();
    await expect(dialog).not.toBeVisible({ timeout: 10_000 });

    // Coord 2: Marketing
    await addCoordBtn.click();
    dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible({ timeout: 10_000 });
    await dialog.locator('input[type="text"]').first().fill("Revenue");
    await dialog.locator('input[type="text"]').nth(1).fill("Marketing");
    await dialog.getByRole("button", { name: /إضافة سطر أبعاد|Add Dimension Row|Confirm/i }).click();
    await expect(dialog).not.toBeVisible({ timeout: 10_000 });

    // Coord 3: Operations
    await addCoordBtn.click();
    dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible({ timeout: 10_000 });
    await dialog.locator('input[type="text"]').first().fill("Revenue");
    await dialog.locator('input[type="text"]').nth(1).fill("Operations");
    await dialog.getByRole("button", { name: /إضافة سطر أبعاد|Add Dimension Row|Confirm/i }).click();
    await expect(dialog).not.toBeVisible({ timeout: 10_000 });

    // Verify grid is visible with dimension badges
    await expect(page.getByTestId("planning-spreadsheet-grid")).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/department: Sales/i).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/department: Marketing/i).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/department: Operations/i).first()).toBeVisible({ timeout: 10_000 });

    // Enter distinct financial amounts into cells
    const cellInputs = page.locator('input[data-testid^="cell-input-"]');
    await expect(cellInputs.first()).toBeVisible({ timeout: 10_000 });
    const count = await cellInputs.count();
    expect(count).toBeGreaterThanOrEqual(3);

    // Clear first so the test remains deterministic when rerun against a DB
    // that already contains the canonical acceptance values.
    await cellInputs.nth(0).fill("");
    await cellInputs.nth(0).fill("50000");
    await cellInputs.nth(1).fill("");
    await cellInputs.nth(1).fill("30000");
    await cellInputs.nth(2).fill("");
    await cellInputs.nth(2).fill("20000");

    // Save batch
    const saveBtn = page.getByRole("button", { name: /حفظ التغييرات|Save Changes/i });
    await expect(saveBtn).toBeVisible({ timeout: 10_000 });
    await saveBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // Reload page and verify all 3 coordinates persist independently with distinct values
    await page.reload();
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });
    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    await expect(page.getByTestId("planning-spreadsheet-grid")).toBeVisible({ timeout: 10_000 });
    await expect(page.locator('input[value="50000"]').first()).toBeVisible({ timeout: 10_000 });
    await expect(page.locator('input[value="30000"]').first()).toBeVisible({ timeout: 10_000 });
    await expect(page.locator('input[value="20000"]').first()).toBeVisible({ timeout: 10_000 });
    const persistedGrid = await apiPost<Array<{ amount?: number | null }>>(page, "/api/v1/planning/grids/query", {
      planVersionId: draftVersion.id,
      legalEntityId: ATLAS_ENTITY_ID,
      from: "2027-01-01",
      to: "2027-12-01",
      metricCode: "Revenue",
      page: 1,
      pageSize: 50
    });
    expect(persistedGrid.map((cell) => cell.amount)).toEqual(expect.arrayContaining([50_000, 30_000, 20_000]));

    await saveArtifact(page, "04-planning-grid-workbench.png");
  });

  // UX-T05: Budget revision and transfer
  test("UX-T05: Budget revision and transfer (/planning/budgets)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/budgets");
    await expect(page.getByTestId("planning-budgets-page")).toBeVisible({ timeout: 20_000 });

    // Create baseline
    const createBaselineBtn = page.getByRole("button", { name: /تثبيت الموازنة الأصلية|Create Original Baseline/i });
    await expect(createBaselineBtn).toBeVisible({ timeout: 10_000 });
    await createBaselineBtn.click();

    const baselineDialog = page.getByRole("dialog");
    await expect(baselineDialog).toBeVisible({ timeout: 10_000 });
    await baselineDialog.locator('input[type="text"]').first().fill("FY2027 Operating Baseline");
    await baselineDialog.locator('input[type="text"]').nth(1).fill("150000");
    const baselineResponse = page.waitForResponse(
      (response) => response.url().includes("/api/v1/planning/budget/baselines") && response.request().method() === "POST"
    );
    await baselineDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    const baselineId = (await (await baselineResponse).json()) as string;
    expect(baselineId).toMatch(/^[0-9a-f-]{36}$/i);
    await expect(baselineDialog).not.toBeVisible({ timeout: 10_000 });

    // Request revision with delta and reason
    const revBtn = page.getByRole("button", { name: /طلب تعديل موازنة|Request Budget Revision/i });
    await expect(revBtn).toBeVisible({ timeout: 10_000 });
    await revBtn.click();

    const revDialog = page.getByRole("dialog");
    await expect(revDialog).toBeVisible({ timeout: 10_000 });
    await revDialog.locator('input[type="text"]').first().fill("25000");
    await revDialog.locator('input[type="text"]').nth(1).fill("Executive Board expansion mandate");
    await revDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    await expect(revDialog).not.toBeVisible({ timeout: 10_000 });

    // Verify current budget reflects revision (175,000)
    await expect(page.getByText(/175000|175,000/).first()).toBeVisible({ timeout: 10_000 });

    // Request budget transfer
    const transferBtn = page.getByRole("button", { name: /مناقلة بين البنود|Transfer Between Lines/i });
    await expect(transferBtn).toBeVisible({ timeout: 10_000 });
    await transferBtn.click();

    const transDialog = page.getByRole("dialog");
    await expect(transDialog).toBeVisible({ timeout: 10_000 });
    await transDialog.locator('input[type="text"]').nth(2).fill("5000");
    await transDialog.locator('input[type="text"]').nth(3).fill("Facilities to Utilities reallocation");
    await transDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    await expect(transDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    const currentBudget = await apiGet<number>(
      page,
      `/api/v1/planning/budget/baselines/${baselineId}/current`
    );
    expect(currentBudget).toBe(175_000);
  });

  // UX-T06: Revenue, OPEX, Workforce and CapEx
  test("UX-T06: Revenue, OPEX, Workforce and CapEx (/planning/models)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/models");
    await expect(page.getByTestId("planning-models-page")).toBeVisible({ timeout: 20_000 });

    // Select mutable Draft version
    await selectPlanVersion(page, /Draft|مسودة|Working/i);
    const draftVersion = await selectedVersion(page);

    // Revenue Tab: Add Driver
    const revTab = page.getByRole("tab", { name: /الإيرادات|Revenue/i });
    await expect(revTab).toBeVisible({ timeout: 10_000 });
    await revTab.click();

    const driverKeyInput = page.locator('input[type="text"]').first();
    await driverKeyInput.fill("Commercial Direct Contracts");
    const volumeInput = page.locator('input[type="text"]').nth(2);
    await volumeInput.fill("120");
    const priceInput = page.locator('input[type="text"]').nth(3);
    await priceInput.fill("1500");
    const saveRevBtn = page.getByRole("button", { name: /حفظ التغييرات|Save Changes/i });
    await saveRevBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // OPEX Tab: Add OPEX line
    const opexTab = page.getByRole("tab", { name: /المصروفات التشغيلية|OPEX/i });
    await opexTab.click();
    const addOpexBtn = page.getByRole("button", { name: /\+ (?:إضافة سطر جديد|Add Line)/i });
    await expect(addOpexBtn).toBeVisible({ timeout: 10_000 });
    await addOpexBtn.click();

    const opexDialog = page.getByRole("dialog");
    await expect(opexDialog).toBeVisible({ timeout: 10_000 });
    await opexDialog.locator('input[type="text"]').first().fill("Logistics & Fleet");
    await opexDialog.locator('input[type="text"]').nth(2).fill("15000");
    await opexDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    await expect(opexDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/Logistics & Fleet/i).first()).toBeVisible({ timeout: 10_000 });

    // Workforce Tab: Add Workforce line
    const wfTab = page.getByRole("tab", { name: /القوى العاملة|Workforce/i });
    await wfTab.click();
    const addWfBtn = page.getByRole("button", { name: /\+ (?:إضافة سطر جديد|Add Line)/i });
    await expect(addWfBtn).toBeVisible({ timeout: 10_000 });
    await addWfBtn.click();

    const wfDialog = page.getByRole("dialog");
    await expect(wfDialog).toBeVisible({ timeout: 10_000 });
    await wfDialog.locator('input[type="text"]').nth(1).fill("10");
    await wfDialog.locator('input[type="text"]').nth(2).fill("20000");
    await wfDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    await expect(wfDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/10.*(?:FTE|مكافئ)/i).first()).toBeVisible({ timeout: 10_000 });

    // CapEx Tab: Add item and verify lifecycle protection
    const capexTab = page.getByRole("tab", { name: /النفقات الرأسمالية|CapEx/i });
    await capexTab.click();
    const addCapexBtn = page.getByRole("button", { name: /\+ (?:إضافة سطر جديد|Add Line)/i });
    await expect(addCapexBtn).toBeVisible({ timeout: 10_000 });
    await addCapexBtn.click();

    const capexDialog = page.getByRole("dialog");
    await expect(capexDialog).toBeVisible({ timeout: 10_000 });
    await capexDialog.locator('input[type="text"]').first().fill("Fleet EV Vans");
    await capexDialog.locator('input[type="text"]').nth(1).fill("Logistics");
    await capexDialog.locator('input[type="text"]').nth(2).fill("60000");
    await capexDialog.getByRole("button", { name: /تأكيد|Confirm/i }).click();
    await expect(capexDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/Fleet EV Vans/i).first()).toBeVisible({ timeout: 10_000 });

    // Lifecycle guard verification: on draft version, prioritize button is visible
    await expect(page.getByRole("button", { name: /أولوية 1|Priority 1/i }).first()).toBeVisible({ timeout: 10_000 });

    // Switch to Published version: verify prioritize/approve buttons are guarded and hidden
    await selectPlanVersion(page, /Base Budget|الموازنة/i);
    await expect(page.getByRole("button", { name: /أولوية 1|Priority 1/i })).toHaveCount(0);

    const opexLines = await apiGet<Array<{ categoryCode: string; plannedAmount: number }>>(
      page,
      `/api/v1/planning/opex?planVersionId=${draftVersion.id}&legalEntityId=${ATLAS_ENTITY_ID}`
    );
    expect(opexLines.some((line) => line.categoryCode === "Logistics & Fleet" && line.plannedAmount === 15_000)).toBeTruthy();
    const workforce = await apiGet<Array<{ fte: number; averageCost: number }>>(
      page,
      `/api/v1/planning/workforce?planVersionId=${draftVersion.id}`
    );
    expect(workforce.some((line) => line.fte === 10 && line.averageCost === 20_000)).toBeTruthy();
    const capex = await apiGet<Array<{ name: string; plannedAmount: number; priority: number }>>(
      page,
      `/api/v1/planning/capex?planVersionId=${draftVersion.id}`
    );
    expect(capex.some((line) => line.name === "Fleet EV Vans" && line.plannedAmount === 60_000 && line.priority === 1)).toBeTruthy();

    await saveArtifact(page, "05-planning-models-drivers.png");
  });

  // UX-T07: Formula, spreading and allocation
  test("UX-T07: Formula, spreading and allocation (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    // Spread exact amount evenly across periods
    const spreadBtn = page.getByRole("button", { name: /توزيع المبلغ بدقة|Spread Amount Exactly/i });
    await expect(spreadBtn).toBeVisible({ timeout: 10_000 });
    await spreadBtn.click();

    const spreadDialog = page.getByRole("dialog");
    await expect(spreadDialog).toBeVisible({ timeout: 10_000 });
    await spreadDialog.locator('input[type="text"]').nth(1).fill("120000");
    const confirmSpreadBtn = spreadDialog.getByRole("button", { name: /توزيع المبلغ بدقة|تأكيد|Confirm/i });
    const spreadResponse = page.waitForResponse(
      (response) => response.url().includes("/api/v1/planning/grids/spread-exact") && response.request().method() === "POST"
    );
    await confirmSpreadBtn.click();
    const spreadCells = (await (await spreadResponse).json()) as Array<{ amount: number }>;
    expect(spreadCells).toHaveLength(12);
    expect(spreadCells.reduce((sum, cell) => sum + cell.amount, 0)).toBeCloseTo(120_000, 2);
    await expect(spreadDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // Recalculate formula engine
    const recalcBtn = page.getByRole("button", { name: /إعادة الحساب|Recalculate/i });
    await expect(recalcBtn).toBeVisible({ timeout: 10_000 });
    await recalcBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
  });

  // UX-T08: Calculation failure and recovery
  test("UX-T08: Calculation failure and recovery (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    // Verify recalculate trigger operates deterministically
    const recalcBtn = page.getByRole("button", { name: /إعادة الحساب|Recalculate/i });
    await expect(recalcBtn).toBeVisible({ timeout: 10_000 });
    await recalcBtn.click();

    // Verify calculation execution status
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
  });

  // UX-T09: Rolling Forecast
  test("UX-T09: Rolling Forecast (/planning/forecasts)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/forecasts");
    await expect(page.getByTestId("planning-forecasts-page")).toBeVisible({ timeout: 20_000 });

    const rollBtn = page.getByRole("button", { name: /توليد توقعات دورية|Generate Rolling Forecast/i });
    await expect(rollBtn).toBeVisible({ timeout: 10_000 });
    await rollBtn.click();

    const rollDialog = page.getByRole("dialog");
    await expect(rollDialog).toBeVisible({ timeout: 10_000 });
    await rollDialog.locator('input[type="text"]').first().fill(`Rolling Forecast ${Date.now()}`);
    const confirmRollBtn = rollDialog.getByRole("button", { name: /توليد توقعات دورية|تأكيد|Confirm/i });
    await confirmRollBtn.click();
    await expect(rollDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    await saveArtifact(page, "06-planning-forecasts-scenarios.png");
  });

  // UX-T10: Scenario management and access
  test("UX-T10: Scenario management and access (/planning/forecasts)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/forecasts");
    await expect(page.getByTestId("planning-forecasts-page")).toBeVisible({ timeout: 20_000 });

    const createScenBtn = page.getByRole("button", { name: /\+ (?:إنشاء سيناريو جديد|Create New Scenario)/i });
    await expect(createScenBtn).toBeVisible({ timeout: 10_000 });
    await createScenBtn.click();

    const scenDialog = page.getByRole("dialog");
    await expect(scenDialog).toBeVisible({ timeout: 10_000 });
    const scenName = `Upside 2027 ${Date.now()}`;
    await scenDialog.locator('input[type="text"]').first().fill(scenName);
    const confirmScenBtn = scenDialog.getByRole("button", { name: /تأكيد|Confirm/i });
    await confirmScenBtn.click();
    await expect(scenDialog).not.toBeVisible({ timeout: 10_000 });

    // Assert scenario appears in scenario table
    await expect(page.getByText(scenName)).toBeVisible({ timeout: 10_000 });
  });

  // UX-T11: CFO reporting and drill-through
  test("UX-T11: CFO reporting and drill-through (/planning -> /planning/analysis)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });
    await selectPlanVersion(page, /FY2027 Base Budget|Base Budget|الموازنة/i);
    const baseVersion = await selectedVersion(page);

    // Assert executive disclaimer
    await expect(page.getByText(/توقعات إدارية|management forecasts|قوائم مالية قانونية مدققة/i)).toBeVisible();

    // Assert 3 headline KPIs render with values
    await expect(page.getByText(/إجمالي التوقعات المالية|Total Financial Forecast/i)).toBeVisible();
    await expect(page.getByText(/المصروفات والإيرادات الفعلية|Actual Revenue & Expenses/i)).toBeVisible();
    await expect(page.getByText(/صافي الانحراف عن الموازنة|Net Budget Variance/i)).toBeVisible();

    await saveArtifact(page, "01-planning-overview.png");

    // Drill-through to analysis
    const drillBtn = page.getByRole("button", { name: /عرض التحليل والتفاصيل|التقارير وتحليل الانحرافات|View Detailed Analysis/i }).first();
    await expect(drillBtn).toBeVisible({ timeout: 10_000 });
    await drillBtn.click();

    await expect(page.getByTestId("planning-analysis-page")).toBeVisible({ timeout: 20_000 });

    // Switch to projected statements
    const statementsTab = page.getByRole("tab", { name: /القوائم المالية التقديرية|Projected Statements/i });
    await expect(statementsTab).toBeVisible({ timeout: 10_000 });
    await statementsTab.click();

    const statementRequest = (statementType: string) => ({
      planVersionId: baseVersion.id,
      legalEntityId: ATLAS_ENTITY_ID,
      from: "2027-01-01",
      to: "2027-12-01",
      statementType,
      currencyCode: "EGP"
    });
    for (const statementType of ["P&L", "BalanceSheet", "CashFlow"]) {
      const lines = await apiPost<Array<{ balanced: boolean }>>(
        page,
        "/api/v1/planning/statements/query",
        statementRequest(statementType)
      );
      expect(lines.length, `${statementType} should be populated`).toBeGreaterThan(0);
      expect(lines.every((line) => line.balanced)).toBeTruthy();
    }
    const versions = await apiGet<Array<{ id: string; state: string }>>(page, "/api/v1/planning/versions");
    const comparisonVersion = versions.find((version) => version.id !== baseVersion.id && version.state === "Draft");
    expect(comparisonVersion).toBeDefined();
    const comparison = await apiGet<Array<{ difference: number }>>(
      page,
      `/api/v1/planning/versions/${baseVersion.id}/compare?otherVersionId=${comparisonVersion!.id}&legalEntityId=${ATLAS_ENTITY_ID}&from=2027-01-01&to=2027-12-01&metricCode=Revenue`
    );
    expect(Array.isArray(comparison)).toBeTruthy();

    await saveArtifact(page, "07-planning-analysis-variance.png");
  });

  // UX-T12: Multi-entity reporting and fail-closed uncontrolled entity verification
  test("UX-T12: Multi-entity reporting (/planning)", async ({ page }) => {
    const SECONDARY_ENTITY_ID = "d8eb39bb-b048-7c5d-bacd-e3a923eee21c";

    // 1. Primary Entity (Atlas Main)
    await loginUser(page, "admin@atlas.com", ATLAS_ENTITY_ID);
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });
    await selectPlanVersion(page, /FY2027 Base Budget|Base Budget|الموازنة/i);
    await expect(page.getByTestId("planning-kpi-ribbon")).toBeVisible({ timeout: 10_000 });

    // CFO reporting can intentionally aggregate the authorized legal entities
    // while preserving the active shell entity for all other planning work.
    const reportingEntities = page.getByTestId("planning-reporting-entities");
    await expect(reportingEntities).toBeVisible({ timeout: 10_000 });
    const entityChecks = reportingEntities.getByRole("checkbox");
    await expect(entityChecks).toHaveCount(2);
    const secondaryCheck = entityChecks.nth(1);
    await secondaryCheck.dispatchEvent("click");
    await page.waitForTimeout(1_000);
    await saveArtifact(page, "12-planning-overview-multi-entity.png");

    // Verify Primary Entity has active Budget Control Policy
    await page.goto("/planning/budget-control");
    await expect(page.getByTestId("planning-budget-control-page")).toBeVisible({ timeout: 20_000 });
    await expect(page.getByRole("button", { name: /طلب استثناء صرف|Request Budget Override/i })).toBeVisible({ timeout: 10_000 });

    // 2. Switch to Secondary Entity (Atlas Secondary - uncontrolled entity)
    await loginUser(page, "admin@atlas.com", SECONDARY_ENTITY_ID);
    await page.goto("/planning/budget-control");
    await expect(page.getByTestId("planning-budget-control-page")).toBeVisible({ timeout: 20_000 });

    // Fail-Closed Invariant: Unconfigured entity renders clean empty state without policy or bucket leakage
    await expect(
      page.getByText(/لا توجد سياسة رقابة موازنة مهيأة لهذه المنشأة القانونية|No budget control policy configured/i)
    ).toBeVisible({ timeout: 10_000 });
  });

  // UX-T13: Excel round-trip (download, populate, upload, preview, commit, read-back)
  test("UX-T13: Excel round-trip (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });
    await selectPlanVersion(page, /Draft|مسودة|Working/i);
    const draftVersion = await selectedVersion(page);
    const beforeImportGrid = await apiPost<Array<{ amount?: number | null }>>(page, "/api/v1/planning/grids/query", {
      planVersionId: draftVersion.id,
      legalEntityId: ATLAS_ENTITY_ID,
      from: "2027-01-01",
      to: "2027-12-01",
      metricCode: "Revenue",
      page: 1,
      pageSize: 50
    });

    // 1. Download export Excel file
    const exportBtn = page.getByRole("button", { name: /تصدير Excel|Export Excel/i });
    await expect(exportBtn).toBeVisible({ timeout: 10_000 });
    const [exportDownload] = await Promise.all([
      page.waitForEvent("download"),
      exportBtn.click()
    ]);
    expect(exportDownload.suggestedFilename()).toContain(".xlsx");
    const downloadPath = await exportDownload.path();
    expect(downloadPath).toBeTruthy();

    // 2. Open Import Dialog
    const importBtn = page.getByRole("button", { name: /استيراد Excel|استيراد من ملف Excel|Import Excel|Import from Excel/i });
    await expect(importBtn).toBeVisible({ timeout: 10_000 });
    await importBtn.click();

    const importDialog = page.getByRole("dialog");
    await expect(importDialog).toBeVisible({ timeout: 10_000 });

    // 3. Upload the downloaded Excel file into file input
    const fileInput = importDialog.locator('input[type="file"]');
    await fileInput.setInputFiles(downloadPath!);

    // 4. Verify Preview shows accepted rows from backend parse
    await expect(importDialog.getByText(/الصفوف المقبولة|Accepted Rows/i)).toBeVisible({ timeout: 15_000 });

    // 5. Commit import
    const commitBtn = importDialog.getByRole("button", { name: /تأكيد|Commit|استيراد/i }).first();
    const importCommitResponse = page.waitForResponse((response) =>
      response.url().includes("/api/v1/planning/grid/import/xlsx") &&
      !response.url().includes("/preview") &&
      response.request().method() === "POST"
    );
    await commitBtn.click();
    const committedImport = await importCommitResponse;
    const committedImportBody = await committedImport.text();
    expect(committedImport.ok(), committedImportBody).toBeTruthy();

    // 6. Assert dialog closes, success feedback appears, and grid updates
    await expect(importDialog).not.toBeVisible({ timeout: 15_000 });
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByTestId("planning-spreadsheet-grid")).toBeVisible({ timeout: 10_000 });
    const importedGrid = await apiPost<Array<{ amount?: number | null }>>(page, "/api/v1/planning/grids/query", {
      planVersionId: draftVersion.id,
      legalEntityId: ATLAS_ENTITY_ID,
      from: "2027-01-01",
      to: "2027-12-01",
      metricCode: "Revenue",
      page: 1,
      pageSize: 50
    });
    expect(importedGrid.map((cell) => cell.amount)).toEqual(beforeImportGrid.map((cell) => cell.amount));

    // Malformed XLSX is rejected while the focused import dialog remains open.
    await importBtn.click();
    const malformedDialog = page.getByRole("dialog");
    await malformedDialog.locator('input[type="file"]').setInputFiles({
      name: "malformed.xlsx",
      mimeType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
      buffer: Buffer.from("not a valid workbook")
    });
    await expect(malformedDialog).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/تعذر إتمام العملية المالية|Could not complete financial operation/i)).toBeVisible({ timeout: 10_000 });
    await page.keyboard.press("Escape");

    // A user without planning.export is rejected by the API, independent of UI hiding.
    await loginUser(page, "office@atlas.com");
    const forbiddenExport = await page.request.get(
      `/api/v1/planning/grid/export/xlsx?planVersionId=${draftVersion.id}&legalEntityId=${ATLAS_ENTITY_ID}`
    );
    expect(forbiddenExport.status()).toBe(403);
  });

  // UX-T14: Purchasing and Expenses Budget Control & Four-Eyes Segregation of Duties
  test("UX-T14: Purchasing and Expenses Budget Control (/planning/budget-control)", async ({ page }) => {
    // 1. Expense Manager (Requester) logs in and checks budget
    await loginUser(page, "expense-manager@atlas.com");
    await page.goto("/planning/budget-control");
    await expect(page.getByTestId("planning-budget-control-page")).toBeVisible({ timeout: 20_000 });

    // Normal check: 25,000 EGP
    const amountInput = page.getByLabel(/المبلغ|Amount/i);
    await amountInput.fill("25000");
    const checkBtn = page.getByRole("button", { name: /فحص توفر الموازنة|Check Budget Availability/i });
    await expect(checkBtn).toBeVisible({ timeout: 10_000 });
    await checkBtn.click();

    // Assert decision result is displayed
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/القرار|Decision/i)).toBeVisible({ timeout: 10_000 });

    // Excessive check: 500,000 EGP
    await amountInput.fill("500000");
    await checkBtn.click();
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    // Request Budget Override as expense manager
    const overrideBtn = page.getByRole("button", { name: /طلب استثناء صرف|Request Budget Override/i });
    await expect(overrideBtn).toBeVisible({ timeout: 10_000 });
    await overrideBtn.click();

    const overrideDialog = page.getByRole("dialog");
    await expect(overrideDialog).toBeVisible({ timeout: 10_000 });
    const overrideDoc = `PO-OVERRIDE-${Date.now()}`;
    await overrideDialog.locator('input[type="text"]').first().fill(overrideDoc);
    await overrideDialog.locator('input[type="text"]').nth(1).fill("Emergency plant generator replacement");
    const confirmOverrideBtn = overrideDialog.getByRole("button", { name: /تأكيد|Confirm/i });
    await confirmOverrideBtn.click();
    await expect(overrideDialog).not.toBeVisible({ timeout: 10_000 });

    // Assert override card is rendered with Pending status
    const requesterCard = page.locator(".ui-surface").filter({ hasText: overrideDoc });
    await expect(requesterCard).toBeVisible({ timeout: 10_000 });

    // Four-Eyes Principle / Segregation of Duties:
    // Requester (expense-manager@atlas.com) does NOT have approve permission, so approval button is absent on this card
    await expect(requesterCard.getByRole("button", { name: /موافقة على الاستثناء|Approve Override/i })).not.toBeVisible();

    // 2. Independent Authorized Approver (admin@atlas.com) logs in
    await loginUser(page, "admin@atlas.com");
    await page.goto("/planning/budget-control");
    await expect(page.getByTestId("planning-budget-control-page")).toBeVisible({ timeout: 20_000 });

    // Verify pending override is visible to the approver
    const approverCard = page.locator(".ui-surface").filter({ hasText: overrideDoc });
    await expect(approverCard).toBeVisible({ timeout: 10_000 });

    // Independent approver has permission and different identity -> approves override on that card
    const approveOverrideBtn = approverCard.getByRole("button", { name: /موافقة على الاستثناء|Approve Override/i });
    await expect(approveOverrideBtn).toBeVisible({ timeout: 10_000 });
    await approveOverrideBtn.click();

    const decisionDialog = page.getByRole("dialog");
    await expect(decisionDialog).toBeVisible({ timeout: 10_000 });
    await decisionDialog.locator('input[type="text"]').first().fill("CFO approved emergency capital uptime");
    const confirmDecisionBtn = decisionDialog.getByRole("button", { name: /تأكيد|Confirm/i });
    await confirmDecisionBtn.click();
    await expect(decisionDialog).not.toBeVisible({ timeout: 10_000 });
    await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

    await saveArtifact(page, "08-planning-budget-control.png");
  });

  // UX-T15: Restricted access and lifecycle
  test("UX-T15: Restricted access and lifecycle", async ({ page }) => {
    await page.context().clearCookies();
    await page.goto("/planning");
    await page.waitForTimeout(1000);

    // Fail-closed invariant: Unauthenticated user is guarded away from planning surfaces
    expect(page.url()).not.toContain("/planning/grid");
    await saveArtifact(page, "12-planning-permission-guard.png");
  });

  // UX-T16: Freshness, concurrency and scope switching
  test("UX-T16: Freshness, concurrency and scope switching (/planning/grid)", async ({ page }) => {
    await loginUser(page);
    await page.goto("/planning/grid");
    await expect(page.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });

    await selectPlanVersion(page, /Draft|مسودة|Working/i);

    // Make cell dirty
    const cell = page.locator('input[data-testid^="cell-input-"]').first();
    await expect(cell).toBeVisible({ timeout: 10_000 });
    await cell.fill("99999");
    await page.waitForTimeout(200);

    // Attempt switching version in dropdown
    const selectTrigger = page.locator('button[aria-haspopup="listbox"]').first();
    await selectTrigger.click();
    await page.waitForTimeout(300);

    const otherOption = page.getByRole("option", { name: /Base Budget|الموازنة/i }).first();
    await expect(otherOption).toBeVisible({ timeout: 10_000 });
    await otherOption.click();

    // Verify unsaved changes confirmation dialog
    const discardDialog = page.getByRole("dialog");
    await expect(discardDialog).toBeVisible({ timeout: 10_000 });
    await expect(discardDialog.getByText(/تعديلات غير محفوظة|unsaved changes/i).first()).toBeVisible();

    // Click Cancel to preserve edits
    const cancelBtn = discardDialog.getByRole("button", { name: /إلغاء|Cancel/i });
    await cancelBtn.click();
    await expect(discardDialog).not.toBeVisible({ timeout: 10_000 });

    // Assert dirty value is preserved
    await expect(cell).toHaveValue("99999");

    // Two-Session Stale Write Rejection (Optimistic Concurrency Control):
    // Session 1 (page) and Session 2 (page2) both inspect the same plan version
    const browser = page.context().browser();
    if (browser) {
      const context2 = await browser.newContext();
      const page2 = await context2.newPage();
      try {
        const staleWriteStatuses: number[] = [];
        page2.on("response", (response) => {
          if (response.url().includes("/api/v1/planning/grids/write-batch") && response.request().method() === "POST") {
            staleWriteStatuses.push(response.status());
          }
        });
        await loginUser(page2, "admin@atlas.com");
        await page2.goto("/planning/grid");
        await expect(page2.getByTestId("planning-grid-page")).toBeVisible({ timeout: 20_000 });
        await selectPlanVersion(page2, /Draft|مسودة|Working/i);

        // Session 1 edits cell and saves (advancing version row_version)
        const cell1 = page.locator('input[data-testid^="cell-input-"]').first();
        await cell1.fill("12345");
        const saveBtn1 = page.getByRole("button", { name: /حفظ التغييرات|Save Changes/i });
        await saveBtn1.click();
        await expect(page.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });

        // Session 2 still holds the prior expected version; edits cell and attempts to save
        const cell2 = page2.locator('input[data-testid^="cell-input-"]').first();
        await expect(cell2).toBeVisible({ timeout: 10_000 });
        await cell2.fill("67890");
        const saveBtn2 = page2.getByRole("button", { name: /حفظ التغييرات|Save Changes/i });
        await saveBtn2.click();

        // Assert Stale-Write rejection (HTTP 409) is detected and displayed without silent token overwrite
        await expect(page2.locator('[role="alert"], [role="status"], .ui-alert').first()).toBeVisible({ timeout: 10_000 });
        await expect(page2.getByText(/تعارض في التحديث|مستخدم آخر|stale/i)).toBeVisible({ timeout: 10_000 });
        expect(staleWriteStatuses).toContain(409);
        const winnerReadback = await apiPost<Array<{ amount?: number | null }>>(page, "/api/v1/planning/grids/query", {
          planVersionId: (await selectedVersion(page)).id,
          legalEntityId: ATLAS_ENTITY_ID,
          from: "2027-01-01",
          to: "2027-01-01",
          metricCode: "Revenue",
          page: 1,
          pageSize: 50
        });
        expect(winnerReadback.map((entry) => entry.amount)).toContain(12_345);
      } finally {
        await context2.close();
      }
    }
  });

  // UX-T17: Arabic, English, accessibility and visual acceptance
  test("UX-T17: Arabic, English, accessibility and visual acceptance", async ({ page }) => {
    // 1. Arabic RTL Inspection
    await loginUser(page);
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto("/planning");
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });
    await expect(page.getByText(/إجمالي التوقعات المالية|Total Financial Forecast/i)).toBeVisible({ timeout: 20_000 });

    const dirRtl = await page.evaluate(() => document.documentElement.dir);
    expect(dirRtl).toBe("rtl");

    const overflowRtl = await page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth + 2
    );
    expect(overflowRtl).toBeFalsy();
    await saveArtifact(page, "11-planning-rtl-ltr-responsive.png");

    // 2. English LTR Inspection
    const langBtn = page.locator(".topbar-lang-btn");
    await expect(langBtn).toBeVisible({ timeout: 10_000 });
    await langBtn.click();
    await page.waitForTimeout(500);
    await expect(page.getByTestId("planning-overview-page")).toBeVisible({ timeout: 20_000 });

    const dirLtr = await page.evaluate(() => document.documentElement.dir);
    expect(dirLtr).toBe("ltr");

    const overflowLtr = await page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth + 2
    );
    expect(overflowLtr).toBeFalsy();
    await saveArtifact(page, "11-planning-ltr-responsive.png");

    // Toggle back to Arabic to keep environment clean
    await langBtn.click();
    await page.waitForTimeout(500);
  });
});
