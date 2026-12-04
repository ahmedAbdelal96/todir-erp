import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const PASSWORD = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? "TodirDev2026!";
const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/sales-runtime-local-20261204-realstack");

test.describe("Sales Intelligence local real-stack acceptance", () => {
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

  test("publishes real Sales totals, evidence and recommendations and renders RTL/mobile", async ({ page }) => {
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
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-initial-ar.png"), fullPage: false });

    await page.getByLabel("نطاق الفرع").selectOption({ label: "جميع الفروع المصرح بها" });
    await page.getByLabel("من تاريخ").fill("2026-12-01");
    await page.getByLabel("إلى تاريخ").fill("2026-12-03");
    const runButton = page.getByRole("button", { name: "بدء تحليل المبيعات" }).first();
    await expect(runButton).toBeVisible();
    const runResponsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await runButton.click();
    runId = ((await (await runResponsePromise).json()) as { runId?: string }).runId;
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

    const evidenceResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/evidence?pageSize=500`, { headers: entityHeaders });
    expect(evidenceResponse.ok()).toBeTruthy();
    const evidence = (await evidenceResponse.json()) as { items: unknown[] };
    expect(evidence.items.length).toBe(7);
    expect(evidence.items.length).toBeLessThanOrEqual(500);
    const recommendationsResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/recommendations`, { headers: entityHeaders });
    expect(recommendationsResponse.ok()).toBeTruthy();
    const recommendations = (await recommendationsResponse.json()) as Array<{ id: string; status: string; version: number; evidenceReferences: string[] }>;
    expect(recommendations.length).toBe(5);
    expect(recommendations.every((item) => item.evidenceReferences.length > 0)).toBeTruthy();

    await expect(page.getByRole("tab", { name: /التوصيات/ })).toBeVisible();
    await page.getByRole("tab", { name: /التوصيات/ }).click();
    await expect(page.getByText("التوصيات المعتمدة")).toBeVisible();
    await page.getByRole("button", { name: "مراجعة" }).first().click();
    await expect(page.getByText("مراجعة واعتماد التوصية")).toBeVisible();
    await page.locator("#sales-rec-note").fill("تمت مراجعة التوصية على المكدس الحقيقي");
    await page.getByTestId("submit-sales-recommendation-review-btn").click();
    await expect(page.getByText("مراجعة واعتماد التوصية")).toBeHidden();
    const reviewedRecommendationsResponse = await page.request.get(`/api/v1/analysis/runs/${runId}/recommendations`, { headers: entityHeaders });
    expect(reviewedRecommendationsResponse.ok()).toBeTruthy();
    const reviewedRecommendations = (await reviewedRecommendationsResponse.json()) as Array<{ status: string }>;
    expect(reviewedRecommendations.some((item) => item.status === "Accepted")).toBeTruthy();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-completed-ar.png"), fullPage: false });
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByTestId("sales-intelligence-page")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-mobile-ar.png"), fullPage: false });
    expect(await page.locator("body").evaluate((body) => body.scrollWidth <= window.innerWidth + 1)).toBeTruthy();

    await page.setViewportSize({ width: 1280, height: 720 });
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: "Sales Intelligence & Growth" })).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "sales-real-desktop-en.png"), fullPage: false });
  });
});
