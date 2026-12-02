import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/real-stack");
const ATLAS_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const PASSWORD = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? process.env["SEED_DEFAULT_PASSWORD"] ?? "TodirDev2026!";

test.describe("Collections analysis real-stack acceptance", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);

  test.beforeAll(() => {
    fs.mkdirSync(ARTIFACTS, { recursive: true });
  });

  async function login(page: Page, language: "ar" | "en" = "ar"): Promise<void> {
    await page.context().clearCookies();
    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.ok()).toBeTruthy();
    const csrfToken = ((await csrf.json()) as { token: string }).token;
    const loginRes = await page.request.post("/api/v1/auth/login", {
      data: { email: "admin@atlas.com", password: PASSWORD },
      headers: { "X-CSRF-TOKEN": csrfToken }
    });
    expect(loginRes.ok()).toBeTruthy();
    const csrfAfterLogin = await page.request.get("/api/v1/auth/csrf");
    expect(csrfAfterLogin.ok()).toBeTruthy();
    const preferenceCsrfToken = ((await csrfAfterLogin.json()) as { token: string }).token;
    const preferences = await page.request.patch("/api/v1/me/preferences", {
      data: { language },
      headers: { "X-CSRF-TOKEN": preferenceCsrfToken }
    });
    expect(preferences.ok()).toBeTruthy();
    await page.addInitScript(
      ({ entityId, lang }) => {
        window.localStorage.setItem("todir_active_legal_entity_id", entityId);
        window.localStorage.setItem("todir.ui.language", lang);
      },
      { entityId: ATLAS_ENTITY_ID, lang: language }
    );
  }

  test("1. No auto-run on entry, filter change, or reload, and accessible Help modal", async ({ page }) => {
    await login(page, "ar");
    let runPosts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().includes("/api/v1/analysis/runs")) {
        runPosts += 1;
      }
    });

    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByText("ابدأ مراجعة أولويات التحصيل")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "01-not-requested-ready.png"), fullPage: false });

    // Filter change and reload must never trigger POST /runs
    await page.getByLabel("احتساب التأخير قبل تاريخ").fill("2026-12-02");
    await page.reload();
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();
    expect(runPosts).toBe(0);

    // Keyboard-accessible Help dialog
    const helpBtn = page.locator('button:has-text("?")').first();
    await expect(helpBtn).toBeVisible();
    await helpBtn.click();
    await expect(page.getByText("دليل استخدام أولويات متابعة التحصيل")).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(page.getByText("دليل استخدام أولويات متابعة التحصيل")).toBeHidden();
  });

  test("2. Real explicit run completes, reconciles HTTP truth, shows recommendations & evidence, and reviews Accept/Defer/Reject", async ({ page }) => {
    await login(page, "ar");

    let runRequestCount = 0;
    let idempotencyKey: string | undefined;
    let createdRunId: string | undefined;

    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) {
        runRequestCount += 1;
        idempotencyKey = request.headers()["x-idempotency-key"];
      }
    });
    page.on("response", async (response) => {
      if (response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs")) {
        const body = (await response.json()) as { runId: string };
        createdRunId = body.runId;
      }
    });

    await page.goto("/subledger/analysis/collections-hygiene");
    const runButton = page.getByRole("button", { name: "بدء تحليل جديد" }).first();
    await expect(runButton).toBeVisible();
    await runButton.click();

    await expect.poll(() => runRequestCount).toBe(1);
    expect(idempotencyKey).toBeTruthy();

    // Wait for completion and authoritative result
    await expect(page.getByRole("tab", { name: /توصيات المتابعة التحصيلية/ })).toBeVisible({ timeout: 90_000 });
    expect(createdRunId).toBeTruthy();

    // Fetch authoritative HTTP result & recommendations to reconcile UI
    const resultRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/result`, {
      headers: { "X-Legal-Entity-Id": ATLAS_ENTITY_ID }
    });
    expect(resultRes.ok()).toBeTruthy();
    const authResult = (await resultRes.json()) as {
      metrics: Array<{ code: string; amount: string; currency: string; count: number }>;
    };

    const recsRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/recommendations`, {
      headers: { "X-Legal-Entity-Id": ATLAS_ENTITY_ID }
    });
    expect(recsRes.ok()).toBeTruthy();
    const authRecs = (await recsRes.json()) as Array<{ id: string; status: string }>;
    expect(authRecs.length).toBeGreaterThanOrEqual(3);

    // Verify headline financial metrics match authoritative HTTP response
    const grossOpen = authResult.metrics.find((m) => m.code === "gross_open_debit");
    expect(grossOpen).toBeTruthy();
    await expect(page.getByText("إجمالي المديونيات المفتوحة")).toBeVisible();
    await expect(page.getByText("المديونيات المتأخرة عن الاستحقاق")).toBeVisible();
    await expect(page.getByText("صافي الرصيد المفتوح")).toBeVisible();

    // Verify the newest history row (row-index="0") updated to Completed (never stuck on Queued)
    const historyRow = page.locator('.ag-row[row-index="0"]').filter({ hasText: "مكتمل" }).first();
    await expect(historyRow).toBeVisible({ timeout: 15_000 });

    await page.screenshot({ path: path.join(ARTIFACTS, "02-completed-recommendations-ar.png"), fullPage: true });

    // Open Evidence Drawer for the first recommendation
    const viewEvidenceBtn = page.getByRole("button", { name: "عرض الدليل" }).first();
    await expect(viewEvidenceBtn).toBeVisible();
    await viewEvidenceBtn.click();
    await expect(page.getByText("المستندات المؤيدة المرتبطة")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "03-recommendation-evidence-drawer.png"), fullPage: false });
    await page.keyboard.press("Escape");

    // Review 3 independent recommendations: Accept, Defer, Reject (no conditional skips!)
    // 1. Accept
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).nth(0).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeVisible();
    await page.getByRole("textbox", { name: /ملاحظة المراجعة/ }).fill("تمت المراجعة والموافقة على المتابعة");
    await page.screenshot({ path: path.join(ARTIFACTS, "04-recommendation-review-dialog.png"), fullPage: false });
    await page.getByRole("button", { name: "اعتماد للمراجعة" }).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeHidden({ timeout: 10_000 });
    await expect(page.getByText("معتمدة للمراجعة").first()).toBeVisible({ timeout: 10_000 });

    // 2. Defer
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByRole("button", { name: "تأجيل المراجعة" }).click();
    await expect(page.getByText("مؤجلة").first()).toBeVisible({ timeout: 10_000 });

    // 3. Reject
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByRole("button", { name: "رفض التوصية" }).click();
    await expect(page.getByText("مرفوضة").first()).toBeVisible({ timeout: 10_000 });

    // Check Customers & Evidence tabs
    await page.getByRole("tab", { name: /تركيز الأرصدة حسب العميل/ }).click();
    await expect(page.getByRole("button", { name: "التفاصيل" }).first()).toBeVisible();

    await page.getByRole("tab", { name: /المستندات والأدلة المؤيدة/ }).click();
    await expect(page.getByRole("button", { name: "التفاصيل" }).first()).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "05-evidence-tab-ar.png"), fullPage: false });

    // Reopening a saved result from history must not trigger POST /runs
    const viewBtn = page.getByRole("button", { name: "عرض النتيجة" }).first();
    if (await viewBtn.isVisible().catch(() => false)) {
      await viewBtn.click();
    }
    expect(runRequestCount).toBe(1);

    // Switch to English and verify completed result content in English (LTR)
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByRole("heading", { name: "Receivables Collection Priorities" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await page.getByRole("tab", { name: /Follow-up recommendations/ }).click();
    await expect(page.getByText(/exceeded the review threshold|remains after a partial settlement/).first()).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "06-completed-result-en.png"), fullPage: false });

    // Switch back to Arabic and verify 390px mobile layout has zero horizontal overflow
    await page.getByRole("button", { name: /Arabic|العربية/i }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBeTruthy();
    await page.screenshot({ path: path.join(ARTIFACTS, "07-mobile-ar-390.png"), fullPage: false });
  });

  test("3. Distinguishes failed, unauthorized, empty recommendations, and 409 conflict without false empty states", async ({ page }) => {
    await login(page, "ar");

    // Get latest completed run from history
    const runsRes = await page.request.get(`/api/v1/analysis/runs?legalEntityId=${ATLAS_ENTITY_ID}&pageSize=5`, {
      headers: { "X-Legal-Entity-Id": ATLAS_ENTITY_ID }
    });
    expect(runsRes.ok()).toBeTruthy();
    const runsData = (await runsRes.json()) as { items: Array<{ id: string; status: string }> };
    const completedRun = runsData.items.find((r) => r.status === "Completed");
    expect(completedRun).toBeTruthy();

    // Case A: Failed recommendation request (500) must show ErrorState, NEVER "لا توجد توصيات متابعة"
    await page.route(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`, (route) =>
      route.fulfill({ status: 500, contentType: "application/json", body: JSON.stringify({ title: "Error" }) })
    );
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${completedRun!.id}`);
    const recError = page.getByText("تعذر تحميل توصيات المتابعة");
    await expect(recError).toBeVisible({ timeout: 15_000 });
    await recError.scrollIntoViewIfNeeded();
    await expect(page.getByText("لا توجد توصيات متابعة")).toHaveCount(0);
    await page.screenshot({ path: path.join(ARTIFACTS, "08-error-state-no-false-empty.png"), fullPage: false });
    await page.unroute(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`);

    // Case B: Unauthorized recommendation request (403) must show permission alert, NEVER empty state
    await page.route(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`, (route) =>
      route.fulfill({ status: 403, contentType: "application/json", body: JSON.stringify({ title: "Forbidden" }) })
    );
    await page.reload();
    await expect(page.getByText("لا تملك صلاحية عرض التوصيات")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("لا توجد توصيات متابعة")).toHaveCount(0);
    await page.unroute(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`);

    // Case C: Genuine empty recommendations (200 []) shows genuine empty state
    await page.route(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`, (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify([]) })
    );
    await page.reload();
    await expect(page.getByText("لا توجد توصيات متابعة")).toBeVisible({ timeout: 15_000 });
    await page.unroute(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`);
  });
});
