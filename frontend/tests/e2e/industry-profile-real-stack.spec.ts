import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const entities = {
  atlas: { email: "admin@atlas.com", primary: "aad8a34b-344c-9e5b-8d58-57f182fc6528", secondary: "d8eb39bb-b048-7c5d-bacd-e3a923eee21c" },
  delta: { email: "admin@delta.com", primary: "bbdcc188-1acc-805e-8721-f43308540a4d", secondary: "39c5d804-3765-d55f-83d1-b7f03dbac529" }
} as const;
const scenario = process.env["W1_PROFILE_SCENARIO"] ?? "none";
const customer = scenario === "real-estate" || scenario === "recovery" ? entities.delta : entities.atlas;
const password = process.env["SEED_DEFAULT_PASSWORD"] ?? process.env["ERP_DEV_PASSWORD"];
const screenshots = path.resolve(process.cwd(), "../artifacts/tmp");
const expectedProfiles: Record<string, string[]> = {
  none: [],
  construction: ["construction"],
  "real-estate": ["real-estate-development"],
  recovery: ["real-estate-development"],
  both: ["construction", "real-estate-development"]
};

test.describe("Industry profile real-stack acceptance", () => {
  test.skip(!password, "A disposable Development Seed password is required.");
  test.skip(!(scenario in expectedProfiles), `Unknown W1_PROFILE_SCENARIO: ${scenario}`);
  test.setTimeout(120_000);

  async function login(page: Page, language: "ar" | "en", entityId = customer.primary): Promise<string> {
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
      data: { email: customer.email, password },
      headers: { "X-CSRF-TOKEN": token }
    });
    expect(response.status(), await response.text()).toBe(200);
    return token;
  }

  async function assertEntitlementBoundary(page: Page, entityId: string): Promise<void> {
    const availableResponse = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${entityId}/available`);
    expect(availableResponse.status()).toBe(200);
    const available = (await availableResponse.json() as { id: string }[]).map(item => item.id).sort();
    expect(available).toEqual([...(expectedProfiles[scenario] ?? [])].sort());
    expect((await page.request.get("/api/v1/platform/industry-profiles")).status()).toBe(404);
    for (const profile of ["construction", "real-estate-development"]) {
      const response = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${entityId}/preview/${profile}`);
      expect(response.status()).toBe(available.includes(profile) ? 200 : 404);
    }
  }

  async function openSettings(page: Page, language: "ar" | "en", entityId = customer.primary): Promise<void> {
    await login(page, language, entityId);
    const preferencesLoaded = page.waitForResponse(response => response.url().endsWith("/api/v1/me/preferences") && response.request().method() === "GET" && response.status() === 200);
    await page.goto(`/settings?workspace=company&tab=industryProfiles&legalEntityId=${entityId}`);
    await preferencesLoaded;
    const switchLanguage = page.getByRole("button", { name: language === "ar" ? "Switch to Arabic" : "التبديل إلى الإنجليزية" });
    if (await switchLanguage.isVisible()) await switchLanguage.click();
    await expect(page.getByRole("heading", { name: language === "ar" ? "إعدادات الشركة" : "Company settings" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", language === "ar" ? "rtl" : "ltr");
    await assertEntitlementBoundary(page, entityId);
  }

  test(`shows only the entitled industry experience (${scenario})`, async ({ page }) => {
    fs.mkdirSync(screenshots, { recursive: true });
    await page.setViewportSize({ width: 1440, height: 1000 });
    await openSettings(page, "ar");
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    if (scenario === "none") {
      await expect(page.getByRole("tab", { name: "الأنشطة التجارية" })).toHaveCount(0);
      await expect(page.getByRole("heading", { name: "الأنشطة التجارية" })).toHaveCount(0);
      await page.screenshot({ path: path.join(screenshots, "w1-industry-none-ar.png") });
    } else {
      await expect(page.getByRole("tab", { name: "الأنشطة التجارية" })).toBeVisible();
      await expect(page.getByRole("heading", { name: "الأنشطة التجارية" })).toBeVisible();
      if (scenario === "construction") {
        await expect(page.getByRole("heading", { name: "المقاولات" })).toBeVisible();
        await expect(page.getByRole("heading", { name: "التطوير العقاري" })).toHaveCount(0);
      } else if (scenario === "real-estate") {
        await expect(page.getByRole("heading", { name: "التطوير العقاري" })).toBeVisible();
        await expect(page.getByRole("heading", { name: "المقاولات" })).toHaveCount(0);
      } else if (scenario === "both") {
        await expect(page.getByRole("heading", { name: "المقاولات" })).toBeVisible();
        await expect(page.getByRole("heading", { name: "التطوير العقاري" })).toBeVisible();
        await expect(page.getByText(/أنشطة متعددة|Mixed activities/i)).toHaveCount(0);
      }
      await expect(page.getByText("إعداد هذا النشاط")).toHaveCount(scenario === "both" ? 0 : 1);
      await page.screenshot({ path: path.join(screenshots, `w1-industry-${scenario}-ar.png`) });

      if (scenario === "real-estate") {
        await page.getByRole("button", { name: "إعداد هذا النشاط" }).click();
        await expect(page.getByRole("dialog")).toBeVisible();
        await page.getByLabel("رمز النشاط").fill("W1-DEV-E2E");
        await page.getByLabel("الاسم").fill("هوية تطوير تجريبية");
        await page.getByRole("button", { name: "حفظ الإعداد" }).click();
        await expect(page.getByText("التطوير العقاري: محدد")).toBeVisible();
        const selected = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${customer.primary}`);
        expect((await selected.json() as { profileId: string }[]).map(item => item.profileId)).toContain("real-estate-development");
        const ownerRecords = await page.request.get(`/api/v1/real-estate-development/legal-entities/${customer.primary}/identities`);
        expect(ownerRecords.status()).toBe(200);
        expect((await ownerRecords.json() as { developmentCode: string }[]).map(item => item.developmentCode)).toContain("W1-DEV-E2E");
        const otherEntity = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${customer.secondary}`);
        expect(await otherEntity.json()).toEqual([]);
        const otherOwnerRecords = await page.request.get(`/api/v1/real-estate-development/legal-entities/${customer.secondary}/identities`);
        expect(otherOwnerRecords.status()).toBe(403);
        const otherEntityPreview = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${customer.secondary}/preview/real-estate-development`);
        expect(otherEntityPreview.status()).toBe(200);
        expect((await otherEntityPreview.json()).selectedActivities).toEqual([]);
        await page.screenshot({ path: path.join(screenshots, "w1-industry-real-estate-saved-ar.png") });
      }
      if (scenario === "construction") {
        await page.getByRole("button", { name: "إعداد هذا النشاط" }).click();
        await expect(page.getByRole("dialog")).toBeVisible();
        await page.getByLabel("المشروع المرتبط").click();
        await page.getByRole("option", { name: /PRJ-/ }).first().click({ timeout: 8_000 });
        await page.getByLabel("رمز النشاط").fill("W1-SITE-E2E");
        await page.getByLabel("الاسم").fill("موقع مقاولات تجريبي");
        await page.getByRole("button", { name: "حفظ الإعداد" }).click();
        await expect(page.getByText("المقاولات: محدد")).toBeVisible();
        const selected = await page.request.get(`/api/v1/platform/industry-profiles/legal-entities/${customer.primary}`);
        expect((await selected.json() as { profileId: string }[]).map(item => item.profileId)).toContain("construction");
        const ownerRecords = await page.request.get(`/api/v1/construction/legal-entities/${customer.primary}/sites`);
        expect(ownerRecords.status()).toBe(200);
        expect((await ownerRecords.json() as { siteCode: string }[]).map(item => item.siteCode)).toContain("W1-SITE-E2E");
        const otherOwnerRecords = await page.request.get(`/api/v1/construction/legal-entities/${customer.secondary}/sites`);
        expect(otherOwnerRecords.status()).toBe(403);
        await page.screenshot({ path: path.join(screenshots, "w1-industry-construction-saved-ar.png") });
      }
      if (scenario === "recovery") {
        const operationId = process.env["W1_RECOVERY_OPERATION_ID"];
        expect(operationId).toBeTruthy();
        const csrf = await page.request.get("/api/v1/auth/csrf");
        const csrfToken = ((await csrf.json()) as { token: string }).token;
        const resumed = await page.request.post(`/api/v1/platform/industry-profiles/legal-entities/${customer.primary}/operations/${operationId}/resume`, {
          data: {},
          headers: { "Idempotency-Key": "w1-real-stack-process-recovery", "X-CSRF-TOKEN": csrfToken }
        });
        expect(resumed.status(), await resumed.text()).toBe(200);
        expect((await resumed.json() as { state: string }).state).toBe("Succeeded");
        await page.reload();
        await expect(page.getByText("التطوير العقاري: محدد")).toBeVisible();
        const primaryRecords = await page.request.get(`/api/v1/real-estate-development/legal-entities/${customer.primary}/identities`);
        expect((await primaryRecords.json() as { developmentCode: string }[]).filter(item => item.developmentCode === "W1-DEV-E2E")).toHaveLength(1);
        await page.screenshot({ path: path.join(screenshots, "w1-industry-recovered-ar.png") });
      }
    }

    const languageSwitch = page.getByRole("button", { name: "التبديل إلى الإنجليزية" });
    if (await languageSwitch.isVisible()) await languageSwitch.click();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: "Company settings" })).toBeVisible();
    if (scenario === "none") {
      await expect(page.getByRole("tab", { name: "Business activities" })).toHaveCount(0);
      await expect(page.getByRole("heading", { name: "Business activities" })).toHaveCount(0);
      await page.screenshot({ path: path.join(screenshots, "w1-industry-none-en.png") });
    } else {
      await expect(page.getByRole("tab", { name: "Business activities" })).toBeVisible();
      if (scenario === "construction") await expect(page.getByRole("heading", { name: "Construction" })).toBeVisible();
      if (scenario === "real-estate") await expect(page.getByRole("heading", { name: "Real estate development" })).toBeVisible();
      if (scenario === "both") {
        await expect(page.getByRole("heading", { name: "Construction" })).toBeVisible();
        await expect(page.getByRole("heading", { name: "Real estate development" })).toBeVisible();
        await expect(page.getByText("Mixed activities")).toHaveCount(0);
      }
      if (scenario === "recovery") await expect(page.getByText("Real estate development: selected")).toBeVisible();
      await page.screenshot({ path: path.join(screenshots, `w1-industry-${scenario}-en.png`) });
    }
  });
});
