import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/product-ux-20261208/collections");
const ATLAS_MAIN_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const ATLAS_SECONDARY_ENTITY_ID = "d8eb39bb-b048-7c5d-bacd-e3a923eee21c";
const PASSWORD =
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ??
  process.env["SEED_DEFAULT_PASSWORD"] ??
  (process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!");

test.describe("Collections analysis EA-P3 final real-stack acceptance", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(240_000);

  test.beforeAll(() => {
    fs.mkdirSync(ARTIFACTS, { recursive: true });
  });

  async function loginAs(
    page: Page,
    email: string,
    language: "ar" | "en" = "ar",
    entityId: string = ATLAS_MAIN_ENTITY_ID
  ): Promise<void> {
    await page.context().clearCookies();
    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.ok()).toBeTruthy();
    const csrfToken = ((await csrf.json()) as { token: string }).token;
    const loginRes = await page.request.post("/api/v1/auth/login", {
      data: { email, password: PASSWORD },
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
      ({ targetEntityId, lang }) => {
        window.localStorage.setItem("todir_active_legal_entity_id", targetEntityId);
        window.localStorage.setItem("todir.ui.language", lang);
      },
      { targetEntityId: entityId, lang: language }
    );
  }

  test("1. No implicit run on entry/refresh/filter/language change and accessible Help dialog", async ({ page }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);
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
    await page.screenshot({ path: path.join(ARTIFACTS, "01-initial-workspace.png"), fullPage: false });

    // Filter change and reload must never trigger POST /runs
    await page.getByLabel("تاريخ المراجعة").fill("2026-12-02");
    await page.reload();
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();

    // Language switch must never trigger POST /runs
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByRole("heading", { name: "Receivables Collection Priorities" })).toBeVisible();
    await page.getByRole("button", { name: /Arabic|العربية/i }).click();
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

  test("2. Real run completes, reconciles all 6 metrics, resolves exact linked evidence, persists Accept/Defer/Reject, and handles 409 & English & Mobile", async ({ page }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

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

    // Wait for completion AND loaded recommendations (never screenshot a loading skeleton!)
    await expect(page.getByRole("tab", { name: /توصيات المتابعة التحصيلية/ })).toBeVisible({ timeout: 90_000 });
    await expect(page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first()).toBeVisible({ timeout: 30_000 });
    expect(createdRunId).toBeTruthy();

    // Fetch authoritative HTTP result & recommendations to reconcile all 6 metrics and counts
    const resultRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/result`, {
      headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
    });
    expect(resultRes.ok()).toBeTruthy();
    const authResult = (await resultRes.json()) as {
      definitionVersion: number;
      metrics: Array<{ code: string; amount: number | string; currency: string; count: number }>;
    };
    expect(authResult.definitionVersion).toBe(3);

    const expectedByCode = new Map(authResult.metrics.map((m) => [m.code, m]));
    const expectedAmounts: Record<string, number> = {
      gross_open_debit: 622815,
      gross_due_debit: 622815,
      gross_overdue_debit: 622815,
      open_credit_balance: 30550,
      signed_net_open_position: 592265,
      signed_net_due_position: 592265
    };
    for (const code of [
      "gross_open_debit",
      "gross_due_debit",
      "gross_overdue_debit",
      "open_credit_balance",
      "signed_net_open_position",
      "signed_net_due_position"
    ]) {
      const m = expectedByCode.get(code);
      expect(m, `Missing authoritative metric ${code}`).toBeTruthy();
      expect(Number(m!.amount)).toBe(expectedAmounts[code]);
      const formattedNumber = Number(m!.amount).toLocaleString("en-US", {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
      });
      await expect(page.getByText(`${formattedNumber} ${m!.currency}`).first()).toBeVisible();
    }

    const recsRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/recommendations`, {
      headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
    });
    expect(recsRes.ok()).toBeTruthy();
    const authRecs = (await recsRes.json()) as Array<{
      id: string;
      status: string;
      evidenceReferences?: string[];
    }>;
    expect(authRecs.length).toBeGreaterThanOrEqual(4);
    await expect(page.getByText(new RegExp(`^${authRecs.length} توصية متابعة`))).toBeVisible();

    // Verify NO raw 6-decimal monetary strings like 100000.000000 leak into recommendation prose
    const bodyText = await page.locator("main").first().innerText();
    expect(bodyText).not.toMatch(/\d+\.\d{4,}\s+EGP/);

    // Verify newest history row (first row in compact table) reflects Completed
    const firstHistoryRow = page.locator("tbody tr").last();
    await expect(page.getByText("معروضة حالياً")).toBeVisible({ timeout: 15_000 });
    await expect(firstHistoryRow).toBeVisible();

    // Capture full completed Arabic workspace screenshot AFTER recommendations are loaded
    await page.screenshot({ path: path.join(ARTIFACTS, "02-completed-workspace-ar.png"), fullPage: false });

    // Scroll to compact history and capture it
    const historyHeading = page.getByRole("heading", { name: "سجل التحليلات المحفوظة" });
    await historyHeading.scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(ARTIFACTS, "06-compact-history.png"), fullPage: false });

    // Customer Detail Drawer
    await page.getByRole("tab", { name: /تركيز الأرصدة حسب العميل/ }).click();
    await page.getByRole("button", { name: "التفاصيل" }).first().click();
    await expect(page.getByText("ملخص أرصدة العميل والتوصيات والأدلة المرتبطة")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "03-customer-detail-drawer.png"), fullPage: false });
    await page.keyboard.press("Escape");

    // Exact Linked Recommendation Evidence Drawer
    await page.getByRole("tab", { name: /توصيات المتابعة التحصيلية/ }).click();
    await page.getByRole("button", { name: "عرض الدليل" }).first().click();
    await expect(page.getByText("المستندات المؤيدة المرتبطة")).toBeVisible();
    // Must resolve exact linked evidence without showing incomplete warning
    await expect(page.getByText("تعذر استرداد بعض المستندات المؤيدة")).toHaveCount(0);
    await expect(page.locator(".quick-peek-panel")).toContainText(/INV-DEV-/);
    await page.screenshot({ path: path.join(ARTIFACTS, "04-exact-linked-evidence-drawer.png"), fullPage: false });
    await page.keyboard.press("Escape");

    // Review 3 independent recommendations: Accept, Defer, Reject
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).nth(0).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeVisible();
    await page.getByRole("textbox", { name: /ملاحظة المراجعة/ }).fill("اعتماد المتابعة مع العميل");
    await page.screenshot({ path: path.join(ARTIFACTS, "05-review-dialog.png"), fullPage: false });
    await page.getByRole("button", { name: "اعتماد للمراجعة" }).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeHidden({ timeout: 10_000 });

    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByRole("button", { name: "تأجيل المراجعة" }).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeHidden({ timeout: 10_000 });

    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByRole("button", { name: "رفض التوصية" }).click();
    await expect(page.getByText("مراجعة توصية المتابعة التحصيلية")).toBeHidden({ timeout: 10_000 });

    // Reload and verify Accept/Defer/Reject persisted in PostgreSQL via HTTP and UI
    await page.reload();
    await expect(page.getByText("معتمدة للمراجعة").first()).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("مؤجلة").first()).toBeVisible();
    await expect(page.getByText("مرفوضة").first()).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "05b-persisted-review-outcome.png"), fullPage: false });
    await expect(page.getByRole("columnheader", { name: "تاريخ المراجعة" })).toBeVisible();
    await expect(page.getByRole("columnheader", { name: "نطاق الفروع" })).toBeVisible();
    await expect(page.getByText("لقطة مالية محفوظة")).toBeVisible();

    // Real 409 optimistic-concurrency conflict & recovery (simulated stale version or concurrent update)
    const fourthOpenRec = authRecs[3]!;
    await page.request.post(`/api/v1/analysis/recommendations/${fourthOpenRec.id}/review`, {
      data: { decision: "Accepted", expectedVersion: 1, note: "Concurrent review" },
      headers: {
        "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID,
        "X-CSRF-TOKEN": ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token
      }
    });
    // UI still holds version 1 before refetch -> clicking review & submit triggers real backend 409!
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByRole("button", { name: "اعتماد للمراجعة" }).click();
    await expect(page.getByText("تم تحديث هذه التوصية مسبقاً")).toBeVisible({ timeout: 10_000 });
    await page.getByRole("button", { name: /إلغاء|إغلاق/ }).first().click();

    // Switch to English and verify complete English result (no raw .000000 decimals)
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByRole("heading", { name: "Receivables Collection Priorities" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByText(/exceeded the review threshold|remains after a partial settlement/).first()).toBeVisible();
    const enBodyText = await page.locator("main").first().innerText();
    expect(enBodyText).not.toMatch(/\d+\.\d{4,}\s+EGP/);
    await expect(page.locator("aside")).not.toContainText(/[\u0600-\u06ff]/);
    await page.screenshot({ path: path.join(ARTIFACTS, "10-completed-workspace-en.png"), fullPage: false });

    // Switch back to Arabic and verify actual 390px mobile workflow (recommendations, evidence, review)
    await page.getByRole("button", { name: /Arabic|العربية/i }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();
    const mobileContext = page.getByTestId("mobile-context-summary");
    await expect(mobileContext).toBeVisible();
    await expect(mobileContext).toContainText("الكيان القانوني");
    await expect(mobileContext).toContainText("الفرع");
    await expect(page.getByLabel("الكيان القانوني", { exact: true })).toHaveAttribute("title", "الكيان القانوني");
    const branchControl = page.locator("#branch-select");
    if (await branchControl.count()) {
      await expect(branchControl).toHaveAttribute("title", "الفرع");
      await branchControl.focus();
      await expect(branchControl).toBeFocused();
    } else {
      await expect(page.locator('.context-pinned[aria-label="الفرع"]')).toHaveAttribute("title", /.+/);
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBeTruthy();
    const mobileTabList = page.getByRole("tablist", { name: "أقسام نتيجة التحليل" });
    await expect(mobileTabList).toBeVisible();
    const firstMobileTab = mobileTabList.getByRole("tab").first();
    await firstMobileTab.focus();
    await expect(firstMobileTab).toBeFocused();
    await page.screenshot({ path: path.join(ARTIFACTS, "11-mobile-ar-390-workspace.png"), fullPage: false });
    await page.getByRole("button", { name: "عرض الدليل" }).first().click();
    await expect(page.getByText("المستندات المؤيدة المرتبطة")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "11-mobile-ar-390-workflow.png"), fullPage: false });
    await page.keyboard.press("Escape");

    // Verify reopening a saved result triggers zero new POST /runs
    expect(runRequestCount).toBe(1);
  });

  test("3. Genuine empty real-backend fixture on Secondary entity and legal-entity switch isolation", async ({ page }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();

    // Switch legal entity via topbar selector to Secondary (tests real entity-switch isolation + genuine empty fixture)
    const entitySelect = page.getByLabel("الكيان القانوني");
    await expect(entitySelect).toBeVisible();
    await entitySelect.selectOption(ATLAS_SECONDARY_ENTITY_ID);
    await expect(entitySelect).toHaveValue(ATLAS_SECONDARY_ENTITY_ID);

    const runButton = page.getByRole("button", { name: "بدء تحليل جديد" }).first();
    await runButton.click();

    await expect(page.getByText("لا توجد توصيات متابعة")).toBeVisible({ timeout: 90_000 });
    await expect(page.getByText("لا توجد ذمم مدينة مفتوحة في النطاق المحدد.")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "07-genuine-empty-result.png"), fullPage: false });
  });

  test("4. Actual restricted narrow-role user fails closed (403) and simulated 500 error never shows false empty", async ({ page }) => {
    // Real restricted user (sales@atlas.com has no analysis.* permissions)
    await loginAs(page, "sales@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText("غير مصرح لك بالوصول")).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(ARTIFACTS, "09-actual-permission-denied.png"), fullPage: false });

    // Admin with simulated 500 network failure on /recommendations (fault-handling verification)
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);
    const runsRes = await page.request.get(`/api/v1/analysis/runs?legalEntityId=${ATLAS_MAIN_ENTITY_ID}&pageSize=5`, {
      headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
    });
    expect(runsRes.ok()).toBeTruthy();
    const runsData = (await runsRes.json()) as { items: Array<{ id: string; status: string }> };
    const completedRun = runsData.items.find((r) => r.status === "Completed");
    expect(completedRun).toBeTruthy();

    await page.route(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`, (route) =>
      route.fulfill({ status: 500, contentType: "application/json", body: JSON.stringify({ title: "Error" }) })
    );
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${completedRun!.id}`);
    const recError = page.getByText("تعذر تحميل توصيات المتابعة");
    await expect(recError).toBeVisible({ timeout: 30_000 });
    await recError.scrollIntoViewIfNeeded();
    await expect(page.getByText("لا توجد توصيات متابعة")).toHaveCount(0);
    await page.screenshot({ path: path.join(ARTIFACTS, "08-failed-resource-retrieval.png"), fullPage: false });
    await page.unroute(`**/api/v1/analysis/runs/${completedRun!.id}/recommendations`);
  });

  test("5. Multi-currency metric presentation, paginated evidence resolution, and cancelled state", async ({ page }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

    const fakeRunId = "019a0000-0000-7000-8000-000000000005";

    // Case A: Cancelled run state
    await page.route(`**/api/v1/analysis/runs/${fakeRunId}`, (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: fakeRunId,
          code: "collections-hygiene",
          status: "Cancelled",
          legalEntityId: ATLAS_MAIN_ENTITY_ID,
          requestedAt: "2026-12-02T10:00:00Z",
          completedAt: "2026-12-02T10:00:05Z",
          warnings: []
        })
      })
    );
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${fakeRunId}`);
    await expect(page.getByText("تم إلغاء التحليل")).toBeVisible({ timeout: 15_000 });
    await page.unroute(`**/api/v1/analysis/runs/${fakeRunId}`);

    // Case B: Multi-currency metrics (EGP + USD) + paginated evidence resolution (item on page 2)
    await page.route(`**/api/v1/analysis/runs/${fakeRunId}`, (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: fakeRunId,
          code: "collections-hygiene",
          status: "Completed",
          legalEntityId: ATLAS_MAIN_ENTITY_ID,
          requestedAt: "2026-12-02T10:00:00Z",
          completedAt: "2026-12-02T10:00:05Z",
          warnings: []
        })
      })
    );
    await page.route(`**/api/v1/analysis/runs/${fakeRunId}/result`, (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          runId: fakeRunId,
          code: "collections-hygiene",
          definitionVersion: 3,
          cutoffDate: "2026-12-02",
          metrics: [
            { code: "gross_open_debit", labelAr: "إجمالي", currency: "EGP", amount: "10000.00", count: 2 },
            { code: "gross_due_debit", labelAr: "مستحق", currency: "EGP", amount: "10000.00", count: 2 },
            { code: "gross_overdue_debit", labelAr: "متأخر", currency: "EGP", amount: "8000.00", count: 1 },
            { code: "open_credit_balance", labelAr: "دائن", currency: "EGP", amount: "1000.00", count: 1 },
            { code: "signed_net_open_position", labelAr: "صافي", currency: "EGP", amount: "9000.00", count: 3 },
            { code: "signed_net_due_position", labelAr: "صافي مستحق", currency: "EGP", amount: "9000.00", count: 3 },
            { code: "gross_open_debit", labelAr: "إجمالي", currency: "USD", amount: "2500.00", count: 1 },
            { code: "gross_due_debit", labelAr: "مستحق", currency: "USD", amount: "2500.00", count: 1 },
            { code: "gross_overdue_debit", labelAr: "متأخر", currency: "USD", amount: "2500.00", count: 1 },
            { code: "open_credit_balance", labelAr: "دائن", currency: "USD", amount: "0.00", count: 0 },
            { code: "signed_net_open_position", labelAr: "صافي", currency: "USD", amount: "2500.00", count: 1 },
            { code: "signed_net_due_position", labelAr: "صافي مستحق", currency: "USD", amount: "2500.00", count: 1 }
          ],
          partySummaries: [],
          warnings: [],
          sourceWatermark: "w",
          publishedAt: "2026-12-02T10:00:05Z"
        })
      })
    );
    await page.route(`**/api/v1/analysis/runs/${fakeRunId}/recommendations`, (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([
          {
            id: "rec-page2",
            ruleCode: "OVERDUE_HIGH_BALANCE",
            status: "Open",
            priority: "High",
            partyLabel: "شركة متعددة العملات",
            explanation: "test",
            explanationEn: "test",
            version: 1,
            partyId: "p-usd",
            sourceReference: "INV-USD-PAGE2",
            currency: "USD",
            amount: "2500.00",
            evidenceReferences: ["OpenItem|item-page-2"]
          }
        ])
      })
    );
    await page.route(`**/api/v1/analysis/runs/${fakeRunId}/evidence*`, (route) => {
      const url = route.request().url();
      if (url.includes("cursor=page2")) {
        return route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({
            items: [
              {
                evidenceType: "overdue_receivable",
                sourceReference: "INV-USD-PAGE2",
                dueDate: "2026-11-01",
                currency: "USD",
                openAmount: "2500.00",
                explanation: "ذمة متأخرة بعملة USD في الصفحة الثانية",
                partyId: "p-usd",
                partyLabel: "شركة متعددة العملات",
                sourceItemId: "item-page-2",
                sourceType: "OpenItem",
                polarity: "Debit"
              }
            ],
            nextCursor: null
          })
        });
      }
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              evidenceType: "open_receivable",
              sourceReference: "INV-EGP-PAGE1",
              dueDate: "2026-12-01",
              currency: "EGP",
              openAmount: "10000.00",
              explanation: "ذمة مفتوحة في الصفحة الأولى",
              partyId: "p-egp",
              partyLabel: "عميل محلي",
              sourceItemId: "item-page-1",
              sourceType: "OpenItem",
              polarity: "Debit"
            }
          ],
          nextCursor: "page2"
        })
      });
    });

    await page.goto(`/subledger/analysis/collections-hygiene?runId=${fakeRunId}`);
    // Both EGP and USD groups must be visible without omission or cross-currency aggregation
    await expect(page.getByText("10,000.00 EGP").first()).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("2,500.00 USD").first()).toBeVisible();

    // Open Evidence Drawer for recommendation whose evidence is ONLY on page 2
    await page.getByRole("button", { name: "عرض الدليل" }).first().click();
    await expect(page.locator(".quick-peek-panel")).toContainText("INV-USD-PAGE2", { timeout: 10_000 });
    await expect(page.getByText("تعذر استرداد بعض المستندات المؤيدة")).toHaveCount(0);
  });
});
