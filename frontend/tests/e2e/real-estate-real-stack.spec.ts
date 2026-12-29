import { test, expect, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const artifacts = process.env.TEST_ARTIFACTS_DIR || path.resolve("../artifacts/real-estate-acceptance/real-stack");

async function login(page: Page, language: "ar" | "en", email = "admin@atlas.com") {
  const password = process.env.ERP_DEV_PASSWORD || process.env.SEED_DEFAULT_PASSWORD || "Bc01Http20261125";
  await page.route("**/api/v1/me/preferences", async route => {
    if (route.request().method() !== "GET") return route.continue();
    const response = await route.fetch();
    if (!response.ok()) return route.fulfill({ response });
    const preferences = await response.json();
    return route.fulfill({ response, json: { ...preferences, language } });
  });
  await page.addInitScript(lang => localStorage.setItem("todir.ui.language", lang), language);
  const csrf = await page.request.get("/api/v1/auth/csrf");
  const { token } = await csrf.json();
  const response = await page.request.post("/api/v1/auth/login", {
    data: { email, password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(response.status()).toBe(200);
}

test.describe("Real Estate Development R01-R04 Real-Stack Acceptance", () => {
  test.beforeAll(() => {
    fs.mkdirSync(artifacts, { recursive: true });
  });

  test.afterEach(async ({ page }) => {
    await page.unrouteAll({ behavior: "ignoreErrors" });
  });

  test("Complete R01-R04 primary journey in Arabic RTL, English LTR, and mobile viewport", async ({ page }) => {
    test.setTimeout(180_000);
    const suffix = String(Date.now()).slice(-5);
    const devCode = `DEV-E2E-${suffix}`;
    const unitCode = `U-${suffix}`;
    const plCode = `PL-${suffix}`;
    const ppCode = `PP-${suffix}`;
    const contractNo = `CNT-${suffix}`;

    // 1. Login in Arabic RTL
    await login(page, "ar");
    await page.goto("/real-estate-development/developments");
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("heading", { name: "إعداد المشروعات والوحدات" })).toBeVisible();

    // 2. RE-UX01: Create Development
    await page.getByRole("button", { name: "إضافة مشروع عقاري" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.getByLabel(/كود المشروع/).fill(devCode);
    await dialog.getByLabel(/الاسم التعريفي/).fill(`مشروع النخيل ${suffix}`);
    await dialog.getByLabel(/مرجع الصلاحية/).fill(`AUTH-${suffix}`);
    await dialog.getByLabel(/مرجع المستند المؤيد/).fill(`EVID-${suffix}`);
    await dialog.getByRole("button", { name: "إضافة مشروع عقاري" }).click();
    await expect(dialog).toBeHidden({ timeout: 15_000 });

    // Open Development Workspace
    await page.getByText(devCode).click();
    await expect(page).toHaveURL(/\/real-estate-development\/developments\/.+/);

    // Add Root Parcel Location
    await page.getByRole("button", { name: "إضافة موقع / مبنى" }).click();
    const locDialog = page.getByRole("dialog");
    await locDialog.getByLabel(/كود الموقع/).fill(`P-${suffix}`);
    await locDialog.getByLabel(/الاسم التعريفي/).fill(`القطعة الرئيسية`);
    await locDialog.getByRole("button", { name: "حفظ" }).click();
    await expect(locDialog).toBeHidden({ timeout: 15_000 });

    // Add Property Unit (Apartment)
    await page.getByRole("button", { name: "إضافة وحدة عقارية" }).click();
    const unitDialog = page.getByRole("dialog");
    await unitDialog.getByLabel(/كود الوحدة/).fill(unitCode);
    await unitDialog.getByLabel(/المساحة التخطيطية/).fill("120");
    await unitDialog.getByLabel(/مرجع المستند المؤيد/).fill(`DEED-${suffix}`);
    await unitDialog.getByRole("button", { name: "إضافة وحدة عقارية" }).click();
    await expect(unitDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByText(unitCode)).toBeVisible();

    // Open Unit Drawer -> Verify Authority -> Release for Sale
    await page.getByText(unitCode).click();
    await page.getByRole("button", { name: "توثيق مستند الصلاحية" }).click();
    const authDialog = page.getByRole("dialog", { name: "توثيق مستند الصلاحية" });
    await authDialog.getByLabel(/مرجع الصلاحية/).fill(`AUTH-${suffix}`);
    await authDialog.getByLabel(/مرجع المستند المؤيد/).fill(`DEED-U-${suffix}`);
    await authDialog.getByLabel(/السبب/).fill("توثيق أولي");
    await authDialog.getByRole("button", { name: "توثيق مستند الصلاحية" }).click();
    await expect(authDialog).toBeHidden({ timeout: 15_000 });

    await page.getByRole("button", { name: "تغيير حالة الطرح" }).click();
    const relDialog = page.getByRole("dialog", { name: "تغيير حالة الطرح" });
    await relDialog.getByLabel(/مرجع الصلاحية/).fill(`REL-AUTH-${suffix}`);
    await relDialog.getByLabel(/مرجع المستند المؤيد/).fill(`REL-DOC-${suffix}`);
    await relDialog.getByLabel(/السبب/).fill("جاهزة للطرح");
    await relDialog.getByRole("button", { name: "حفظ" }).click();
    await expect(relDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByRole("dialog", { name: unitCode }).getByText("مطروحة للبيع")).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "re-ux01-workspace-ar.png"), fullPage: true });

    // 3. RE-UX02: Available Properties Search & Inspector
    await page.goto("/real-estate-development");
    await page.getByPlaceholder("بحث بكود الوحدة...").fill(unitCode);
    await expect(page.locator("table").getByText(unitCode)).toBeVisible({ timeout: 15_000 });
    await expect(page.locator("table").getByText("متاحة").first()).toBeVisible();
    await page.locator("table").getByText(unitCode).click();
    await expect(page.getByRole("dialog", { name: unitCode }).getByText("نوع الحق")).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "re-ux02-ar-desktop.png"), fullPage: true });

    // 4. RE-UX03: Price List, Payment Plan & Offer
    await page.goto("/real-estate-development/pricing");
    await page.getByRole("button", { name: "إنشاء قائمة أسعار" }).click();
    const plDialog = page.getByRole("dialog");
    await plDialog.getByLabel(/الكود/).fill(plCode);
    await plDialog.getByLabel(/الاسم التعريفي/).fill(`قائمة أسعار ${suffix}`);
    await plDialog.getByRole("button", { name: "حفظ" }).click();
    await expect(plDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByText(plCode)).toBeVisible();
    const plPublishBtn = page.getByRole("row", { name: new RegExp(plCode) }).getByRole("button", { name: "اعتماد ونشر القائمة" });
    await plPublishBtn.click();
    await expect(plPublishBtn).toBeHidden({ timeout: 15_000 });

    await page.getByRole("button", { name: "إنشاء خطة سداد" }).click();
    const ppDialog = page.getByRole("dialog");
    await ppDialog.getByLabel(/الكود/).fill(ppCode);
    await ppDialog.getByLabel(/الاسم التعريفي/).fill(`خطة سداد ${suffix}`);
    await ppDialog.getByRole("button", { name: "حفظ" }).click();
    await expect(ppDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByText(ppCode)).toBeVisible();
    const ppPublishBtn = page.getByRole("row", { name: new RegExp(ppCode) }).getByRole("button", { name: "اعتماد ونشر الخطة" });
    await ppPublishBtn.click();
    await expect(ppPublishBtn).toBeHidden({ timeout: 15_000 });

    // Prepare & Preview Offer from unit context
    await page.goto("/real-estate-development");
    await page.getByPlaceholder("بحث بكود الوحدة...").fill(unitCode);
    await expect(page.locator("table").getByText(unitCode)).toBeVisible({ timeout: 15_000 });
    await page.locator("table").getByText(unitCode).click();
    await page.getByRole("button", { name: "إعداد عرض أسعار" }).click();
    await expect(page).toHaveURL(/\/real-estate-development\/offers\/new.+/);
    await page.getByRole("button", { name: "حساب ومعاينة العرض" }).click();
    await expect(page.getByText(/1,000,000/).first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "حفظ عرض الأسعار" }).click();
    await expect(page).toHaveURL(/\/real-estate-development\/offers\/(?!new).+/);
    await page.getByRole("button", { name: "إصدار العرض للعميل" }).click();
    await expect(page.getByText("صادر للعميل")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByRole("button", { name: "حجز الوحدة بهذا العرض" })).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "re-ux03-offer-ar.png"), fullPage: true });

    // 5. RE-UX04a: Customer Inquiry
    await page.goto("/real-estate-development/inquiries");
    await page.getByRole("button", { name: "تسجيل طلب اهتمام" }).first().click();
    const inqDialog = page.getByRole("dialog");
    await inqDialog.getByLabel(/مرجع القناة/).fill(`LEAD-${suffix}`);
    await inqDialog.getByRole("button", { name: "تسجيل طلب اهتمام" }).click();
    await expect(inqDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByText(`LEAD-${suffix}`)).toBeVisible();
    await expect(page.getByText("النص غير متاح")).toHaveCount(0);
    await page.screenshot({ path: path.join(artifacts, "re-ux04a-inquiries-ar.png"), fullPage: true });

    // 6. RE-UX04b: Reserve Unit directly from Issued Offer (Offer -> Reservation continuity)
    await page.goto("/real-estate-development/offers");
    await page.getByText(unitCode).first().click();
    await expect(page.getByRole("button", { name: "حجز الوحدة بهذا العرض" })).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "حجز الوحدة بهذا العرض" }).click();
    const resDialog = page.getByRole("dialog", { name: "حجز الوحدة" });
    await resDialog.getByLabel(/مرجع القناة/).fill(`RES-SRC-${suffix}`);
    await resDialog.getByRole("button", { name: "حجز الوحدة" }).click();
    await expect(resDialog).toBeHidden({ timeout: 15_000 });

    await expect(page).toHaveURL(/\/real-estate-development\/reservations/);
    await expect(page.locator("table").getByText(devCode).first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("row", { name: new RegExp(devCode) }).first().getByRole("button", { name: "عرض التفاصيل" }).click();
    await expect(page.getByText("لم يتم ربط إيصال دفعة موثق بعد")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("النص غير متاح")).toHaveCount(0);
    await page.screenshot({ path: path.join(artifacts, "re-ux04b-reservations-ar.png"), fullPage: true });

    // 7. RE-UX05: Convert Reservation to Sales Contract (preserving Offer 2-row schedule)
    await page.getByRole("button", { name: "تحويل إلى عقد بيع" }).click();
    await expect(page).toHaveURL(/\/real-estate-development\/contracts\/new\?reservationId=.+/);
    await expect(page.getByText("تحويل من حجز قائم")).toBeVisible({ timeout: 15_000 });
    await expect(page.locator("input[value='200000']").first()).toBeVisible({ timeout: 15_000 });
    await page.getByLabel(/رقم العقد/).fill(contractNo);
    await page.getByLabel(/مرجع المستند المؤيد/).fill(`SIGN-DOC-${suffix}`);
    await page.getByRole("button", { name: "تسجيل عقد البيع" }).click();
    await expect(page).toHaveURL(/\/real-estate-development\/contracts\/(?!new).+/);
    await expect(page.getByText(contractNo)).toBeVisible({ timeout: 15_000 });
    await expect(page.getByRole("heading", { name: "عقد بيع" })).toBeVisible();
    await expect(page.getByText("أطراف العقد")).toBeVisible();
    await expect(page.getByText("جدول السداد")).toBeVisible();
    await expect(page.getByText(/200,000/).first()).toBeVisible();
    await expect(page.getByText(/800,000/).first()).toBeVisible();
    await expect(page.getByText("قيد المراجعة القانونية")).toBeVisible();
    await expect(page.getByText("غير مطلوب مالياً")).toBeVisible();
    await expect(page.getByText("لم يُسلّم")).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "re-ux05-contract-ar.png"), fullPage: true });

    // 8. Responsive Mobile Check (Arabic RTL)
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/real-estate-development");
    await expect(page.getByRole("heading", { name: "الوحدات العقارية" })).toBeVisible();
    await expect(page.getByRole("button", { name: "عرض التفاصيل" }).first()).toBeVisible({ timeout: 15_000 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
    expect(overflow).toBe(false);
    await page.screenshot({ path: path.join(artifacts, "re-ux02-ar-mobile.png"), fullPage: true });

    // 9. English LTR Check
    await page.setViewportSize({ width: 1280, height: 800 });
    await login(page, "en");
    await page.goto("/real-estate-development");
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: "Properties" })).toBeVisible();
    await expect(page.locator("table").first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "re-ux02-en-desktop.png"), fullPage: true });

    await page.goto("/real-estate-development/contracts");
    await page.getByText(contractNo).click();
    await expect(page).toHaveURL(/\/real-estate-development\/contracts\/.+/);
    await expect(page.getByRole("heading", { name: "Sales Contract" })).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("Contract Parties")).toBeVisible();
    await expect(page.getByText("Payment Schedule")).toBeVisible();
    await expect(page.getByText("Pending Legal Review").first()).toBeVisible();
    await expect(page.getByText("Not Financially Posted").first()).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "re-ux05-contract-en.png"), fullPage: true });
  });

  test("Unentitled tenant delta.com cannot access Real Estate Development", async ({ page }) => {
    await login(page, "ar", "admin@delta.com");
    await page.goto("/real-estate-development");
    await expect(page.getByText(/غير مصرح|غير متاح|ليست لديك الصلاحية|Access Denied/i)).toBeVisible({ timeout: 15_000 });
  });
});
