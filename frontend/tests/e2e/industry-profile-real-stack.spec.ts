import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const entityId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
interface IndustryProfileSelection { profileId: string; profileVersion: string; state: string; version: number }
const password = process.env["SEED_DEFAULT_PASSWORD"] ?? process.env["ERP_DEV_PASSWORD"];
const screenshots = path.resolve(process.cwd(), "../artifacts/tmp");

test.describe("Industry profile preview real stack", () => {
  test.skip(!password, "A disposable Development Seed password is required.");
  test.setTimeout(120_000);

  async function login(page: Page, language: "ar" | "en"): Promise<void> {
    await page.context().clearCookies();
    await page.addInitScript(({ selectedEntity, selectedLanguage }) => {
      sessionStorage.setItem("erp.current.legalEntityId", selectedEntity);
      localStorage.setItem("todir.ui.language", selectedLanguage);
      localStorage.setItem("i18nextLng", selectedLanguage);
    }, { selectedEntity: entityId, selectedLanguage: language });
    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.ok()).toBeTruthy();
    const token = ((await csrf.json()) as { token: string }).token;
    const response = await page.request.post("/api/v1/auth/login", {
      data: { email: "admin@atlas.com", password },
      headers: { "X-CSRF-TOKEN": token }
    });
    const responseBody = await response.text();
    expect(response.status(), responseBody).toBe(200);
  }

  test("previews sector blockers in Arabic and English without changing data", async ({ page }) => {
    fs.mkdirSync(screenshots, { recursive: true });
    await page.setViewportSize({ width: 1365, height: 900 });
    await login(page, "ar");
    const before = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${entityId}`);
    const beforeBody = await before.text();
    expect(before.status(), beforeBody).toBe(200);
    const beforeSelections = JSON.parse(beforeBody) as IndustryProfileSelection[];

    await page.goto(`/settings?workspace=company&tab=industryProfiles&legalEntityId=${entityId}`);
    await expect(page.getByRole("heading", { name: "الأنشطة التجارية" })).toBeVisible();
    await page.getByRole("button", { name: "مراجعة المتطلبات" }).first().click();
    await expect(page.getByText("لم تُسجّل القدرة التجارية المطلوبة في المنصة بعد.")).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.screenshot({ path: path.join(screenshots, "w1-industry-preview-ar.png"), fullPage: false });

    const after = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${entityId}`);
    const afterBody = await after.text();
    expect(after.status(), afterBody).toBe(200);
    expect(JSON.parse(afterBody) as IndustryProfileSelection[]).toEqual(beforeSelections);

    const english = page.getByRole("button", { name: "التبديل إلى الإنجليزية" });
    if (await english.isVisible()) await english.click();
    await expect(page.getByRole("heading", { name: "Business activities" })).toBeVisible();
    await expect(page.getByText("The required business capability has not been registered in the platform.")).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await page.screenshot({ path: path.join(screenshots, "w1-industry-preview-en.png"), fullPage: false });
  });
});
