import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/real-stack");
const ATLAS_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const PASSWORD = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? process.env["SEED_DEFAULT_PASSWORD"] ?? "TodirDev2026!";

test.describe("Collections analysis real-stack acceptance", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);

  test.beforeAll(() => fs.mkdirSync(ARTIFACTS, { recursive: true }));

  async function login(page: Page): Promise<void> {
    await page.context().clearCookies();
    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.ok()).toBeTruthy();
    const csrfToken = (await csrf.json() as { token: string }).token;
    const login = await page.request.post("/api/v1/auth/login", {
      data: { email: "admin@atlas.com", password: PASSWORD },
      headers: { "X-CSRF-TOKEN": csrfToken },
    });
    expect(login.ok()).toBeTruthy();
    const csrfAfterLogin = await page.request.get("/api/v1/auth/csrf");
    expect(csrfAfterLogin.ok()).toBeTruthy();
    const preferenceCsrfToken = (await csrfAfterLogin.json() as { token: string }).token;
    const preferences = await page.request.patch("/api/v1/me/preferences", {
      data: { language: "ar" },
      headers: { "X-CSRF-TOKEN": preferenceCsrfToken },
    });
    expect(preferences.ok()).toBeTruthy();
    await page.addInitScript((entityId) => {
      window.localStorage.setItem("todir_active_legal_entity_id", entityId);
      window.localStorage.setItem("todir.ui.language", "ar");
    }, ATLAS_ENTITY_ID);
  }

  test("renders the scoped Arabic workflow and completes a real analysis", async ({ page }) => {
    await login(page);
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText("تحليل تحصيلات العملاء", { exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "بدء التحليل" })).toBeVisible();
    await expect(page.getByLabel("المستحق قبل")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "01-analysis-empty-ready.png"), fullPage: false });

    const runButton = page.getByRole("button", { name: "بدء التحليل" });
    let runRequestCount = 0;
    let idempotencyKey: string | undefined;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().includes("/api/v1/analysis/runs")) {
        runRequestCount += 1;
        idempotencyKey = request.headers()["x-idempotency-key"];
      }
    });
    await runButton.click();
    await expect(runButton).toBeDisabled();
    expect(runRequestCount).toBe(1);
    expect(idempotencyKey).toBeTruthy();
    await expect(page.getByText(/ملخص الذمم المدينة|جاري تجهيز نتيجة التحليل|التحليل قيد التجهيز/)).toBeVisible({ timeout: 30_000 });
    await expect(page.getByText("ملخص الذمم المدينة", { exact: true })).toBeVisible({ timeout: 90_000 });
    await expect(page.getByText("تركيز الأرصدة حسب العميل", { exact: true })).toBeVisible();
    await expect(page.getByText("سجل التحليلات", { exact: true })).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "02-analysis-completed.png"), fullPage: true });

    const accept = page.getByRole("button", { name: "اعتماد الاقتراح للمراجعة" }).first();
    if (await accept.isVisible().catch(() => false)) {
      await accept.click();
      await expect(accept).toBeDisabled({ timeout: 10_000 });
    }
    await page.screenshot({ path: path.join(ARTIFACTS, "03-analysis-review-action.png"), fullPage: false });
  });

  test("does not create a run on opening, filtering, or refresh, and keeps the layout usable in English", async ({ page }) => {
    await login(page);
    let runPosts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().includes("/api/v1/analysis/runs")) runPosts += 1;
    });
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText("تحليل تحصيلات العملاء", { exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.getByLabel("المستحق قبل").fill("2026-01-01");
    await page.reload();
    expect(runPosts).toBe(0);

    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByText("Collections Hygiene", { exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await page.setViewportSize({ width: 390, height: 844 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBeTruthy();
  });
});
