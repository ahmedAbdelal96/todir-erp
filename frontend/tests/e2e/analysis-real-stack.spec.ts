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
    await page.addInitScript((entityId) => {
      window.localStorage.setItem("todir_active_legal_entity_id", entityId);
    }, ATLAS_ENTITY_ID);
  }

  test("renders the scoped Arabic workflow and completes a real analysis", async ({ page }) => {
    await login(page);
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText("تحليل تحصيلات العملاء", { exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "بدء التحليل" })).toBeVisible();
    await expect(page.getByLabel("المستحق قبل")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "01-analysis-empty-ready.png"), fullPage: false });

    await page.getByRole("button", { name: "بدء التحليل" }).click();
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
});
