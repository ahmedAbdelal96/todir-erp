import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const OTHER_ENTITY_ID = "bbdcc188-1acc-805e-8721-f43308540a4d";
const PASSWORD = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? (process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!");
const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/product-ux-20261208/sales");

test.describe("Sales Intelligence local real-stack acceptance", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);
  test.beforeAll(() => fs.mkdirSync(ARTIFACTS, { recursive: true }));

  async function loginAs(page: Page, language: "ar" | "en" = "ar"): Promise<void> {
    await page.context().clearCookies();
    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.ok()).toBeTruthy();
    const token = ((await csrf.json()) as { token: string }).token;
    const login = await page.request.post("/api/v1/auth/login", {
      data: { email: "admin@atlas.com", password: PASSWORD },
      headers: { "X-CSRF-TOKEN": token }
    });
    expect(login.ok()).toBeTruthy();
    const preferenceCsrf = await page.request.get("/api/v1/auth/csrf");
    expect(preferenceCsrf.ok()).toBeTruthy();
    await page.request.patch("/api/v1/me/preferences", {
      data: { language },
      headers: { "X-CSRF-TOKEN": ((await preferenceCsrf.json()) as { token: string }).token }
    });
    await page.addInitScript((entityId) => {
      window.localStorage.setItem("todir_active_legal_entity_id", entityId);
      window.localStorage.setItem("todir.ui.language", "ar");
    }, ENTITY_ID);
  }

  test("publishes a populated real recommendation and renders RTL/mobile", async ({ page }) => {
    await loginAs(page);
    let runPosts = 0;
    let runId: string | undefined;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) runPosts++;
    });
    await page.goto("/sales/analysis/intelligence");
    await expect(page.getByTestId("sales-intelligence-page")).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    expect(runPosts).toBe(0);
    await page.getByTestId("sales-intel-period-preset").selectOption("currentMonth");
    await expect(page.getByTestId("sales-intel-period-preset")).toHaveValue("currentMonth");
    await page.getByTestId("sales-intel-period-preset").selectOption("custom");
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-initial-ar.png"), fullPage: false });

    const branchScope = page.getByLabel("نطاق الفرع");
    if (await branchScope.count()) await branchScope.selectOption({ label: "جميع الفروع المصرح بها" });
    await page.getByLabel("من تاريخ").fill("2026-12-01");
    await page.getByLabel("إلى تاريخ").fill("2026-12-03");
    const runButton = page.getByRole("button", { name: "عرض التحليل" }).first();
    await expect(runButton).toBeVisible();
    const runResponsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await runButton.click();
    const runResponse = await runResponsePromise;
    if (!runResponse.ok()) throw new Error(`Sales run submission failed: ${runResponse.status()} ${await runResponse.text()}`);
    runId = ((await runResponse.json()) as { runId?: string }).runId;
    await expect.poll(() => runPosts).toBe(1);
    expect(runId).toBeTruthy();

    const entityHeaders = { "X-Legal-Entity-Id": ENTITY_ID };
    await expect.poll(async () => {
      const statusResponse = await page.request.get(`/api/v1/analysis/runs/${runId}`, { headers: entityHeaders });
      return statusResponse.ok() ? ((await statusResponse.json()) as { status: string }).status : `HTTP-${statusResponse.status()}`;
    }, { timeout: 90_000 }).toBe("Completed");
    const resultResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/result`, { headers: entityHeaders });
    if (!resultResponse.ok()) throw new Error(`Result request failed for ${runId}: ${resultResponse.status()} ${await resultResponse.text()}`);
    const result = (await resultResponse.json()) as {
      metrics: Array<{ code: string; amount: number | string; currency: string }>;
      sales?: { channels: Array<{ channel: string; currency: string; netSales: number | string }> };
    };
    const metric = result.metrics.find((item) => item.code === "sales_net_total");
    expect(metric?.currency).toBe("EGP");
    expect(Number(metric?.amount)).toBe(2200);
    expect(result.sales?.channels).toEqual(expect.arrayContaining([
      expect.objectContaining({ channel: "AnonymousPos", currency: "EGP", netSales: 500 }),
      expect.objectContaining({ channel: "NamedPos", currency: "EGP", netSales: 700 }),
      expect.objectContaining({ channel: "UnknownLegacyOrigin", currency: "EGP", netSales: 1000 })
    ]));
    await expect(page.getByRole("tab", { name: /التوصيات/ })).toBeVisible({ timeout: 30_000 });
    await expect(page.getByText(/الفترة الحالية: .*الفترة السابقة:/)).toBeVisible();
    await expect(page.getByText(/ما قبل/)).toHaveCount(0);

    const evidenceResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/evidence?pageSize=500`, { headers: entityHeaders });
    expect(evidenceResponse.ok()).toBeTruthy();
    const evidence = (await evidenceResponse.json()) as { items: unknown[] };
    expect(evidence.items.length).toBeGreaterThan(0);
    expect(evidence.items.length).toBeLessThanOrEqual(500);
    const recommendationsResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/recommendations`, { headers: entityHeaders });
    expect(recommendationsResponse.ok()).toBeTruthy();
    const recommendations = (await recommendationsResponse.json()) as Array<{ id: string; status: string; version: number; evidenceReferences: string[] }>;
    expect(recommendations.length).toBeGreaterThan(0);
    expect(recommendations.every((item) => item.evidenceReferences.length > 0)).toBeTruthy();

    await page.getByRole("tab", { name: "الملخص" }).click();
    await expect(page.getByText("الملخص التنفيذي")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-summary-ar.png"), fullPage: false });

    await page.getByRole("tab", { name: "القنوات" }).click();
    await expect(page.getByText("المبيعات حسب القناة")).toBeVisible();
    await expect(page.getByText("نقاط البيع (مبيعات نقدية عامة)")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-channels-ar.png"), fullPage: false });

    await page.getByRole("tab", { name: "العملاء والمنتجات والفروع" }).click();
    await expect(page.getByText("تحليل العملاء والمنتجات والفروع")).toBeVisible();
    await expect(page.getByLabel("تصفية حسب البعد")).toContainText("العملاء");
    await expect(page.getByLabel("تصفية حسب البعد")).toContainText("المنتجات");
    await expect(page.getByLabel("تصفية حسب البعد")).toContainText("الفروع");
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-dimensions-ar.png"), fullPage: false });

    await expect(page.getByRole("tab", { name: /التوصيات/ })).toBeVisible();
    await page.getByRole("tab", { name: /التوصيات/ }).click();
    await expect(page.getByText("توصيات لتحسين المبيعات")).toBeVisible();
    await expect(page.getByText("مبلغ مرصود في بيانات المبيعات المحددة؛ لا يمثل توقعاً أو وفراً مضموناً.")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-recommendations-ar.png"), fullPage: false });
    await page.getByRole("button", { name: "مراجعة التوصية" }).first().click();
    const reviewDialog = page.getByRole("dialog");
    await expect(reviewDialog.getByText("مراجعة التوصية")).toBeVisible();
    await page.locator("#sales-rec-note").fill("تمت مراجعة التوصية على المكدس الحقيقي");
    await page.getByTestId("submit-sales-recommendation-review-btn").click();
    await expect(reviewDialog).toBeHidden();
    const reviewedRecommendationsResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/recommendations`, { headers: entityHeaders });
    expect(reviewedRecommendationsResponse.ok()).toBeTruthy();
    const reviewedRecommendations = (await reviewedRecommendationsResponse.json()) as Array<{ status: string }>;
    expect(reviewedRecommendations.some((item) => item.status === "Accepted")).toBeTruthy();

    await page.getByRole("tab", { name: "تفاصيل الأرقام والمصادر" }).click();
    await expect(page.getByText("تفاصيل الأرقام ومصادرها")).toBeVisible();
    await expect(page.getByText("سجل الأدلة الداعمة")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-source-details-ar.png"), fullPage: false });

    const historyResponse = await page.request.get(
      `/api/v1/analysis/runs?legalEntityId=${ENTITY_ID}&code=sales-intelligence&pageSize=20`,
      { headers: entityHeaders }
    );
    expect(historyResponse.ok()).toBeTruthy();
    const history = (await historyResponse.json()) as { items: Array<{ id: string; code: string; fromDate?: string; toDate?: string; branchId?: string | null }> };
    expect(history.items).toEqual(expect.arrayContaining([expect.objectContaining({ id: runId, code: "sales-intelligence" })]));
    expect(history.items.find((item) => item.id === runId)).toMatchObject({
      fromDate: "2026-12-01",
      toDate: "2026-12-03"
    });
    expect(Object.prototype.hasOwnProperty.call(history.items.find((item) => item.id === runId), "branchId")).toBeTruthy();

    const idempotencyBody = {
      code: "sales-intelligence",
      legalEntityId: ENTITY_ID,
      fromDate: "2026-12-01",
      toDate: "2026-12-03",
      dateBasis: "DocumentDate",
      pageSize: 500
    };
    const idempotencyKey = `sales-real-idempotency-${runId}`;
    const idempotencyCsrfResponse = await page.request.get("/api/v1/auth/csrf");
    expect(idempotencyCsrfResponse.ok()).toBeTruthy();
    const idempotencyCsrf = ((await idempotencyCsrfResponse.json()) as { token: string }).token;
    const idempotencyFirst = await page.request.post("/api/v1/analysis/runs", {
      data: idempotencyBody,
      headers: { ...entityHeaders, "X-CSRF-TOKEN": idempotencyCsrf, "X-Idempotency-Key": idempotencyKey }
    });
    const idempotencySecond = await page.request.post("/api/v1/analysis/runs", {
      data: idempotencyBody,
      headers: { ...entityHeaders, "X-CSRF-TOKEN": idempotencyCsrf, "X-Idempotency-Key": idempotencyKey }
    });
    expect(idempotencyFirst.ok()).toBeTruthy();
    expect(idempotencySecond.ok()).toBeTruthy();
    const firstIdempotentRun = (await idempotencyFirst.json()) as { runId: string; existing: boolean };
    const secondIdempotentRun = (await idempotencySecond.json()) as { runId: string; existing: boolean };
    expect(firstIdempotentRun.existing).toBeFalsy();
    expect(secondIdempotentRun.existing).toBeTruthy();
    expect(secondIdempotentRun.runId).toBe(firstIdempotentRun.runId);

    const cancellationCsrf = await page.request.get("/api/v1/auth/csrf");
    expect(cancellationCsrf.ok()).toBeTruthy();
    const cancellationRun = await page.request.post("/api/v1/analysis/runs", {
      data: idempotencyBody,
      headers: {
        ...entityHeaders,
        "X-CSRF-TOKEN": ((await cancellationCsrf.json()) as { token: string }).token,
        "X-Idempotency-Key": `sales-real-cancel-${runId}`
      }
    });
    expect(cancellationRun.ok()).toBeTruthy();
    const cancellationRunId = ((await cancellationRun.json()) as { runId: string }).runId;
    const cancelResponse = await page.request.post(`/api/v1/analysis/runs/${cancellationRunId}/cancel`, {
      headers: { ...entityHeaders, "X-CSRF-TOKEN": ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token }
    });
    expect(cancelResponse.status()).toBe(202);
    await expect.poll(async () => {
      const response = await page.request.get(`/api/v1/analysis/runs/${cancellationRunId}`, { headers: entityHeaders });
      return response.ok() ? ((await response.json()) as { status: string }).status : `HTTP-${response.status()}`;
    }, { timeout: 90_000 }).toMatch(/^(Cancelled|Completed)$/);
    const cancellationStatusResponse = await page.request.get(`/api/v1/analysis/runs/${cancellationRunId}`, { headers: entityHeaders });
    expect(cancellationStatusResponse.ok()).toBeTruthy();
    expect((await cancellationStatusResponse.json() as { status: string }).status).toBe("Cancelled");

    const otherEntityHistory = await page.request.get(
      `/api/v1/analysis/runs?legalEntityId=${OTHER_ENTITY_ID}&code=sales-intelligence&pageSize=20`,
      { headers: { "X-Legal-Entity-Id": OTHER_ENTITY_ID } }
    );
    expect(otherEntityHistory.ok()).toBeTruthy();
    const otherHistory = (await otherEntityHistory.json()) as { items: Array<{ id: string }> };
    expect(otherHistory.items.some((item) => item.id === runId)).toBeFalsy();
    for (const path of [
      `/api/v1/analysis/runs/${runId}`,
      `/api/v1/analysis/runs/${runId}/result`,
      `/api/v1/analysis/runs/${runId}/evidence?pageSize=500`,
      `/api/v1/analysis/runs/${runId}/recommendations`
    ]) {
      const response = await page.request.get(path, { headers: { "X-Legal-Entity-Id": OTHER_ENTITY_ID } });
      expect([403, 404], `${path} returned ${response.status()}`).toContain(response.status());
    }

    await page.getByRole("tab", { name: /التحليلات السابقة/ }).click();
    await expect(page.getByText("التحليلات السابقة")).toBeVisible();
    await expect(page.getByText("الفترة محل التحليل")).toBeVisible();
    await expect(page.getByRole("columnheader", { name: "نطاق الفروع" })).toBeVisible();
    await expect(page.getByText(/من .* إلى .*/).first()).toBeVisible();
    await expect(page.getByText("جميع الفروع المصرح بها").last()).toBeVisible();
    const cancelledHistoryRow = page.locator("tr").filter({ hasText: "ملغى" }).first();
    await expect(cancelledHistoryRow).toBeVisible();
    await expect(cancelledHistoryRow.getByRole("button", { name: "عرض النتائج" })).toHaveCount(0);
    await expect(cancelledHistoryRow.getByRole("button", { name: "عرض الحالة" })).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-history-ar.png"), fullPage: false });
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-completed-ar.png"), fullPage: false });
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByTestId("sales-intelligence-page")).toBeVisible();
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
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-mobile-ar.png"), fullPage: false });
    expect(await page.locator("body").evaluate((body) => body.scrollWidth <= window.innerWidth + 1)).toBeTruthy();
    await expect(page.getByTestId("sales-analysis-tabs")).toBeVisible();
    await expect(page.getByTestId("sales-analysis-tabs").getByRole("tab", { name: /التحليلات السابقة/ })).toHaveAttribute("aria-selected", "true");

    await page.setViewportSize({ width: 1280, height: 720 });
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: "Sales Analysis", exact: true })).toBeVisible();
    await expect(page.locator("aside")).not.toContainText(/[\u0600-\u06ff]/);
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-desktop-en.png"), fullPage: false });
  });

  test("renders a genuine empty or suppressed recommendation state separately", async ({ page }) => {
    await loginAs(page);
    await page.goto("/sales/analysis/intelligence");
    await expect(page.getByTestId("sales-intelligence-page")).toBeVisible();
    const branchScope = page.getByLabel("نطاق الفرع");
    if (await branchScope.count()) await branchScope.selectOption({ label: "جميع الفروع المصرح بها" });
    await page.getByLabel("من تاريخ").fill("2035-01-01");
    await page.getByLabel("إلى تاريخ").fill("2035-01-03");
    const runResponsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await page.getByRole("button", { name: "عرض التحليل" }).first().click();
    const runResponse = await runResponsePromise;
    if (!runResponse.ok()) throw new Error(`Empty Sales run submission failed: ${runResponse.status()} ${await runResponse.text()}`);
    const runId = ((await runResponse.json()) as { runId: string }).runId;
    const entityHeaders = { "X-Legal-Entity-Id": ENTITY_ID };
    await expect.poll(async () => {
      const statusResponse = await page.request.get(`/api/v1/analysis/runs/${runId}`, { headers: entityHeaders });
      return statusResponse.ok() ? ((await statusResponse.json()) as { status: string }).status : `HTTP-${statusResponse.status()}`;
    }, { timeout: 90_000 }).toBe("Completed");
    const recommendationsResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/recommendations`, { headers: entityHeaders });
    expect(recommendationsResponse.ok()).toBeTruthy();
    expect(await recommendationsResponse.json()).toEqual([]);
    await page.getByRole("tab", { name: /التوصيات/ }).click();
    await expect(page.getByText("لا توجد معاملات مبيعات في هذه الفترة")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-empty-ar.png"), fullPage: false });
  });

  test("does not present a failed history run as an available result", async ({ page }) => {
    await loginAs(page);
    await page.route("**/api/v1/analysis/runs?*", async (route) => {
      const response = await route.fetch();
      const payload = (await response.json()) as {
        items?: Array<Record<string, unknown>>;
        nextCursor?: string | null;
      };
      payload.items = [
        ...(payload.items ?? []),
        {
          id: "00000000-0000-0000-0000-000000000503",
          code: "sales-intelligence",
          legalEntityId: ENTITY_ID,
          status: "Failed",
          requestedAt: "2026-12-08T09:00:00Z",
          completedAt: null,
          failureCode: "analysis.sales_source_unavailable",
          warnings: []
        }
      ];
      await route.fulfill({ response, json: payload });
    });
    await page.goto("/sales/analysis/intelligence");
    const failedHistoryRow = page.locator("tr").filter({ hasText: "فشل" }).first();
    await expect(failedHistoryRow).toBeVisible();
    await expect(failedHistoryRow.getByRole("button", { name: "عرض النتائج" })).toHaveCount(0);
    await expect(failedHistoryRow.getByRole("button", { name: "عرض الحالة" })).toBeVisible();
  });
});
